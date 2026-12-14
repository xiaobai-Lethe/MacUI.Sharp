using System.Diagnostics;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Implements Wayland <c>wl_keyboard::repeat_info</c> timer-driven key repeat scheduling with
/// sub-millisecond cadence accumulation, per-step burst capping, and zero-idle-wake behavior
/// when no repeatable key is held.
/// </summary>
public sealed class WaylandKeyRepeatController
{
    /// <summary>
    /// Default repeat rate (keys per second) used before the Wayland compositor sends
    /// <c>wl_keyboard::repeat_info</c>.
    /// </summary>
    public const int DefaultRatePerSecond = 25;

    /// <summary>
    /// Default initial delay (milliseconds) used before the Wayland compositor sends
    /// <c>wl_keyboard::repeat_info</c>.
    /// </summary>
    public const int DefaultDelayMs = 400;

    /// <summary>
    /// Maximum supported repeat rate (keys per second).
    /// </summary>
    public const int MaxRatePerSecond = 120;

    /// <summary>
    /// Maximum supported initial repeat delay (milliseconds).
    /// </summary>
    public const int MaxDelayMs = 5000;

    // Tolerance for IEEE-754 rounding when accumulating fractional intervals (1000.0 / rate).
    private const double SubMillisecondEpsilon = 1e-6;

    // Standard Linux kernel evdev keycodes for modifier and lock keys (<linux/input-event-codes.h>).
    private const uint EvdevKeyLeftCtrl = 29u;
    private const uint EvdevKeyLeftShift = 42u;
    private const uint EvdevKeyRightShift = 54u;
    private const uint EvdevKeyLeftAlt = 56u;
    private const uint EvdevKeyCapsLock = 58u;
    private const uint EvdevKeyNumLock = 69u;
    private const uint EvdevKeyScrollLock = 70u;
    private const uint EvdevKeyRightCtrl = 97u;
    private const uint EvdevKeyRightAlt = 100u;
    private const uint EvdevKeyLeftMeta = 125u;
    private const uint EvdevKeyRightMeta = 126u;

    private readonly object _sync = new();
    private readonly Func<long> _clockMillisecondsProvider;

    private int _ratePerSecond = DefaultRatePerSecond;
    private int _delayMs = DefaultDelayMs;
    private bool _hasActiveKey;
    private uint _activeRawKeycode;
    private MacKey _activeKey;
    private string? _activeText;
    private MacKeyModifiers _activeModifiers;
    private uint _activeGeneration;
    private long _nextRepeatWholeMs;
    private double _nextRepeatFracMs;

    /// <summary>
    /// Initializes a new <see cref="WaylandKeyRepeatController"/> instance.
    /// </summary>
    /// <param name="clockMillisecondsProvider">
    /// Optional monotonic millisecond clock provider used for scheduling and testing.
    /// When <see langword="null"/>, defaults to <see cref="Stopwatch.GetTimestamp"/> converted to milliseconds.
    /// </param>
    public WaylandKeyRepeatController(Func<long>? clockMillisecondsProvider = null)
    {
        _clockMillisecondsProvider = clockMillisecondsProvider ?? DefaultClockMilliseconds;
    }

    /// <summary>
    /// Gets the configured key repeat rate in keys per second (<c>0</c> indicates repeat is disabled).
    /// </summary>
    public int RatePerSecond
    {
        get
        {
            lock (_sync)
                return _ratePerSecond;
        }
        private set => _ratePerSecond = value;
    }

    /// <summary>
    /// Gets the configured initial delay in milliseconds before key repeat begins.
    /// </summary>
    public int DelayMs
    {
        get
        {
            lock (_sync)
                return _delayMs;
        }
        private set => _delayMs = value;
    }

    /// <summary>
    /// Gets a value indicating whether a repeatable key is currently held and repeat is enabled.
    /// </summary>
    public bool IsRepeatingKeyActive
    {
        get
        {
            lock (_sync)
                return _hasActiveKey && _ratePerSecond > 0;
        }
    }

    /// <summary>
    /// Gets the raw Linux evdev keycode of the currently repeating key, or <c>0</c> if none is active.
    /// </summary>
    public uint ActiveRawKeycode
    {
        get
        {
            lock (_sync)
                return _hasActiveKey ? _activeRawKeycode : 0u;
        }
    }

    /// <summary>
    /// Applies compositor <c>wl_keyboard::repeat_info</c> settings.
    /// </summary>
    /// <param name="ratePerSecond">
    /// Repeat rate in keys per second, clamped to <c>[0, 120]</c>.
    /// A value of <c>0</c> disables repeat and immediately cancels any active repeating key.
    /// </param>
    /// <param name="delayMs">
    /// Initial delay in milliseconds before repeating starts, clamped to <c>[0, 5000]</c>.
    /// </param>
    public void Configure(int ratePerSecond, int delayMs)
    {
        int clampedRate = MathHelper.Clamp(ratePerSecond, 0, MaxRatePerSecond);
        int clampedDelay = MathHelper.Clamp(delayMs, 0, MaxDelayMs);

        lock (_sync)
        {
            RatePerSecond = clampedRate;
            DelayMs = clampedDelay;

            if (clampedRate == 0)
                ClearActiveKeyLocked();
        }
    }

    /// <summary>
    /// Records a key press event and schedules the initial repeat deadline if the key is repeatable
    /// and key repeat is enabled.
    /// </summary>
    /// <param name="rawKeycode">Raw Linux evdev keycode delivered by <c>wl_keyboard::key</c>.</param>
    /// <param name="key">Translated <see cref="MacKey"/> value.</param>
    /// <param name="text">Optional printable UTF-8 text associated with the key press.</param>
    /// <param name="modifiers">Active keyboard modifier flags at the time of press.</param>
    public void OnKeyPressed(uint rawKeycode, MacKey key, string? text, MacKeyModifiers modifiers)
    {
        if (IsNonRepeatableKey(rawKeycode, key, text))
            return;

        lock (_sync)
        {
            if (_ratePerSecond <= 0)
                return;

            long now = _clockMillisecondsProvider();
            _hasActiveKey = true;
            _activeRawKeycode = rawKeycode;
            _activeKey = key;
            _activeText = text;
            _activeModifiers = modifiers;
            _activeGeneration = unchecked(_activeGeneration + 1u);
            _nextRepeatWholeMs = now > long.MaxValue - _delayMs ? long.MaxValue : now + _delayMs;
            _nextRepeatFracMs = 0.0;
        }
    }

    /// <summary>
    /// Updates the modifier flags applied to future repeated events without altering the current
    /// repeat schedule cadence.
    /// </summary>
    /// <param name="modifiers">Updated <see cref="MacKeyModifiers"/> flags.</param>
    public void UpdateModifiers(MacKeyModifiers modifiers)
    {
        lock (_sync)
        {
            if (_hasActiveKey)
                _activeModifiers = modifiers;
        }
    }

    /// <summary>
    /// Cancels the active key repeat if <paramref name="rawKeycode"/> matches the currently repeating key.
    /// </summary>
    /// <param name="rawKeycode">Raw Linux evdev keycode of the released key.</param>
    public void OnKeyReleased(uint rawKeycode)
    {
        lock (_sync)
        {
            if (_hasActiveKey && _activeRawKeycode == rawKeycode)
                ClearActiveKeyLocked();
        }
    }

    /// <summary>
    /// Cancels any active key repeat immediately. Should be invoked on <c>wl_keyboard::leave</c>,
    /// focus loss, or window hide.
    /// </summary>
    public void CancelAll()
    {
        lock (_sync)
        {
            ClearActiveKeyLocked();
        }
    }

    /// <summary>
    /// Computes the remaining time in milliseconds until the next repeat event is due.
    /// </summary>
    /// <returns>
    /// <see cref="int.MaxValue"/> when no repeatable key is active or repeat is disabled
    /// (preserving 0% idle CPU usage); otherwise the non-negative delay in milliseconds until
    /// the next due repeat.
    /// </returns>
    public int GetNextRepeatDelayMs()
    {
        lock (_sync)
        {
            if (!_hasActiveKey || _ratePerSecond <= 0)
                return int.MaxValue;

            long now = _clockMillisecondsProvider();
            if (_nextRepeatWholeMs < now)
                return 0;

            ulong wholeDiff = unchecked((ulong)_nextRepeatWholeMs - (ulong)now);
            if (wholeDiff >= (ulong)int.MaxValue)
                return int.MaxValue;

            double remaining = wholeDiff + _nextRepeatFracMs;
            if (remaining <= SubMillisecondEpsilon)
                return 0;

            double ceiled = Math.Ceiling(remaining - SubMillisecondEpsilon);
            if (ceiled >= int.MaxValue)
                return int.MaxValue;

            return (int)ceiled;
        }
    }

    /// <summary>
    /// Emits due repeat events for the currently active key up to <paramref name="maxRepeatsPerStep"/>.
    /// If additional repeats remain overdue after hitting the per-step cap (for example after process
    /// sleep or suspend), the schedule fast-forwards cleanly past the current timestamp so stale bursts
    /// do not flood the editor.
    /// </summary>
    /// <param name="emitRepeat">Callback invoked for each due repeat event.</param>
    /// <param name="maxRepeatsPerStep">Maximum number of repeats emitted during a single step call.</param>
    /// <returns>The number of emitted repeat events.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="emitRepeat"/> is <see langword="null"/>.</exception>
    public int Step(Action<MacKey, string?, MacKeyModifiers> emitRepeat, int maxRepeatsPerStep = 8)
    {
        if (emitRepeat == null)
            throw new ArgumentNullException(nameof(emitRepeat));

        if (maxRepeatsPerStep <= 0)
            return 0;

        lock (_sync)
        {
            if (!_hasActiveKey || _ratePerSecond <= 0)
                return 0;
        }

        long now = _clockMillisecondsProvider();
        int emitted = 0;
        uint initialGeneration = 0u;

        while (emitted < maxRepeatsPerStep)
        {
            MacKey key;
            string? text;
            MacKeyModifiers modifiers;

            lock (_sync)
            {
                if (!_hasActiveKey || _ratePerSecond <= 0)
                    break;

                if (emitted == 0)
                {
                    initialGeneration = _activeGeneration;
                }
                else if (_activeGeneration != initialGeneration)
                {
                    break;
                }

                if (!IsRepeatDueLocked(now))
                    break;

                key = _activeKey;
                text = _activeText;
                modifiers = _activeModifiers;

                double intervalMs = 1000.0 / _ratePerSecond;
                AdvanceNextRepeatLocked(intervalMs);
                emitted++;

                if (emitted >= maxRepeatsPerStep && IsRepeatDueLocked(now))
                    FastForwardPastLocked(now, intervalMs);
            }

            emitRepeat(key, text, modifiers);
        }

        return emitted;
    }

    private void ClearActiveKeyLocked()
    {
        _hasActiveKey = false;
        _activeRawKeycode = 0u;
        _activeKey = MacKey.Unknown;
        _activeText = null;
        _activeModifiers = MacKeyModifiers.None;
        _nextRepeatWholeMs = 0L;
        _nextRepeatFracMs = 0.0;
    }

    private bool IsRepeatDueLocked(long now)
    {
        if (now > _nextRepeatWholeMs)
            return true;

        if (now < _nextRepeatWholeMs)
            return false;

        return _nextRepeatFracMs <= SubMillisecondEpsilon;
    }

    private void AdvanceNextRepeatLocked(double intervalMs)
    {
        double totalFrac = _nextRepeatFracMs + intervalMs;
        long wholeAdvance = (long)Math.Floor(totalFrac);
        double remainderFrac = totalFrac - wholeAdvance;

        if (remainderFrac >= 1.0 - SubMillisecondEpsilon)
        {
            wholeAdvance += 1L;
            remainderFrac = 0.0;
        }
        else if (remainderFrac < SubMillisecondEpsilon)
        {
            remainderFrac = 0.0;
        }

        _nextRepeatWholeMs = _nextRepeatWholeMs > long.MaxValue - wholeAdvance
            ? long.MaxValue
            : _nextRepeatWholeMs + wholeAdvance;
        _nextRepeatFracMs = remainderFrac;
    }

    private void FastForwardPastLocked(long now, double intervalMs)
    {
        _nextRepeatWholeMs = now;
        _nextRepeatFracMs = 0.0;
        AdvanceNextRepeatLocked(intervalMs);
    }

    private static bool IsNonRepeatableKey(uint rawKeycode, MacKey key, string? text)
    {
        // MacKey does not declare standalone modifier or lock enum members (Left/Right Shift,
        // Ctrl, Alt, Meta, CapsLock, NumLock, ScrollLock); those keys translate to MacKey.Unknown
        // with no printable text. Ignore unmapped non-text keys and standard evdev modifier/lock
        // keycodes when they do not resolve to a mapped repeatable MacKey.
        if (key == MacKey.Unknown && (string.IsNullOrEmpty(text) || IsModifierOrLockEvdevKey(rawKeycode)))
            return true;

        return false;
    }

    private static bool IsModifierOrLockEvdevKey(uint rawKeycode) => rawKeycode switch
    {
        EvdevKeyLeftCtrl
            or EvdevKeyLeftShift
            or EvdevKeyRightShift
            or EvdevKeyLeftAlt
            or EvdevKeyCapsLock
            or EvdevKeyNumLock
            or EvdevKeyScrollLock
            or EvdevKeyRightCtrl
            or EvdevKeyRightAlt
            or EvdevKeyLeftMeta
            or EvdevKeyRightMeta => true,
        _ => false
    };

    private static long DefaultClockMilliseconds()
    {
        long timestamp = Stopwatch.GetTimestamp();
        long frequency = Stopwatch.Frequency;
        if (frequency <= 0L)
            return 0L;

        long seconds = timestamp / frequency;
        long remainder = timestamp % frequency;
        return (seconds * 1000L) + ((remainder * 1000L) / frequency);
    }
}
