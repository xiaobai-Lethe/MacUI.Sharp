using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Native Linux file and folder dialog provider implementing <see cref="IMacFileDialogProvider"/>.
/// Prefers the XDG Desktop Portal (<c>org.freedesktop.portal.FileChooser</c> via <c>gdbus</c>) inside
/// Flatpak/Snap sandboxes or whenever the portal service is available on the session bus, falling back
/// cleanly to <c>zenity</c> (Zenity 3.x and 4.0+ compatible) and <c>kdialog</c> without shell execution,
/// and provides pure RFC-8089 <c>file://</c> URI and CLI argument helpers for testing and X11 drag-and-drop.
/// </summary>
public sealed class LinuxFileDialogProvider : IMacFileDialogProvider
{
    private const int DefaultProcessTimeoutMs = 10 * 60 * 1000;
    private const int VersionProbeTimeoutMs = 1500;
    private const int PortalProbeTimeoutMs = 500;
    private const int PortalCallTimeoutMs = 5000;
    private const int StdoutDrainGraceMs = 500;
    private const int ModalWaitPumpSliceMs = 16;

    private static readonly char[] PathSeparators = { '/', '\\' };
    private static readonly object s_probeSync = new();
    private static bool s_toolsProbed;
    private static string? s_gdbusPath;
    private static string? s_zenityPath;
    private static string? s_kdialogPath;
    private static bool s_portalProbed;
    private static bool s_portalAvailable;
    private static bool s_zenityVersionProbed;
    private static bool s_zenitySupportsConfirmOverwrite;
    private static bool s_zenityKnownV4OrHigher;
    private static long s_portalTokenCounter;
    private static volatile Action? s_portalWaitPumpCallback;

    /// <summary>
    /// Gets or sets an optional UI-thread event-pump callback invoked in short (~16 ms) slices
    /// while waiting for a modal XDG Desktop Portal, <c>zenity</c>, or <c>kdialog</c> dialog to complete.
    /// Wired by <see cref="LinuxPlatformHost"/> so X11 <c>_NET_WM_PING</c> keep-alive replies, expose
    /// repaints, and Wayland protocol events continue being serviced while native modal dialogs are open.
    /// </summary>
    public static Action? PortalWaitPumpCallback
    {
        get => s_portalWaitPumpCallback;
        set => s_portalWaitPumpCallback = value;
    }

    /// <summary>
    /// Gets the resolved <c>gdbus</c> binary path on Linux, or <see langword="null"/> if unavailable.
    /// </summary>
    public static string? GdbusPath
    {
        get
        {
            EnsureToolsProbed();
            return s_gdbusPath;
        }
    }

    /// <summary>
    /// Gets the resolved <c>zenity</c> binary path on Linux, or <see langword="null"/> if unavailable.
    /// </summary>
    public static string? ZenityPath
    {
        get
        {
            EnsureToolsProbed();
            return s_zenityPath;
        }
    }

    /// <summary>
    /// Gets the resolved <c>kdialog</c> binary path on Linux, or <see langword="null"/> if unavailable.
    /// </summary>
    public static string? KDialogPath
    {
        get
        {
            EnsureToolsProbed();
            return s_kdialogPath;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the process is running inside a Flatpak or Snap Linux sandbox.
    /// </summary>
    public static bool IsSandboxedEnvironment =>
        PlatformInfo.IsLinux &&
        (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("FLATPAK_ID")) ||
         !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SNAP")));

    /// <summary>
    /// Gets a value indicating whether the XDG Desktop Portal (<c>org.freedesktop.portal.Desktop</c>)
    /// is reachable via <c>gdbus</c> on the active Linux desktop session bus.
    /// </summary>
    public static bool IsXdgPortalAvailable => ProbeXdgPortalAvailability();

    /// <summary>
    /// Gets a value indicating whether at least one supported Linux native dialog backend
    /// (XDG Desktop Portal, <c>zenity</c>, or <c>kdialog</c>) is available.
    /// </summary>
    public static bool IsAvailable =>
        PlatformInfo.IsLinux &&
        (IsXdgPortalAvailable || !string.IsNullOrEmpty(ZenityPath) || !string.IsNullOrEmpty(KDialogPath));

    /// <summary>
    /// Probes <c>zenity --version</c> once (cached) to determine whether the installed Zenity binary supports
    /// the legacy <c>--confirm-overwrite</c> flag (removed in Zenity 4.0+). Defaults to <see langword="false"/>
    /// on Zenity 4.0+, when unparseable, on timeout, or on non-Linux hosts.
    /// </summary>
    public static bool SupportsZenityConfirmOverwrite()
    {
        if (!PlatformInfo.IsLinux)
            return false;

        EnsureToolsProbed();

        string? zenityPath;
        lock (s_probeSync)
        {
            if (s_zenityVersionProbed)
                return s_zenitySupportsConfirmOverwrite;

            zenityPath = s_zenityPath;
            if (string.IsNullOrEmpty(zenityPath))
            {
                s_zenityVersionProbed = true;
                s_zenitySupportsConfirmOverwrite = false;
                return false;
            }
        }

        bool supported = false;
        bool knownV4OrHigher = false;
        if (RunProcessCaptureOutput(zenityPath!, new[] { "--version" }, VersionProbeTimeoutMs, pumpUi: false, out int exitCode, out string stdout, out _) &&
            exitCode == 0 &&
            TryParseZenityMajorVersion(stdout, out int major))
        {
            supported = major > 0 && major < 4;
            knownV4OrHigher = major >= 4;
        }

        lock (s_probeSync)
        {
            s_zenitySupportsConfirmOverwrite = supported;
            s_zenityKnownV4OrHigher = knownV4OrHigher;
            s_zenityVersionProbed = true;
            return s_zenitySupportsConfirmOverwrite;
        }
    }

    /// <summary>
    /// Parses the text emitted by <c>zenity --version</c> and returns <see langword="true"/> only when
    /// a valid Zenity major version strictly below 4 (e.g. <c>3.44.0</c>) is detected.
    /// Returns <see langword="false"/> for Zenity 4.0+ (where <c>--confirm-overwrite</c> was removed) or unparseable output.
    /// </summary>
    public static bool ParseZenitySupportsConfirmOverwrite(string? versionOutput)
    {
        return TryParseZenityMajorVersion(versionOutput, out int major) && major > 0 && major < 4;
    }

    private static bool TryParseZenityMajorVersion(string? versionOutput, out int major)
    {
        major = 0;
        if (string.IsNullOrWhiteSpace(versionOutput))
            return false;

        string text = versionOutput!.Trim();
        int start = 0;
        while (start < text.Length && !char.IsDigit(text[start]))
            start++;

        if (start >= text.Length)
            return false;

        int end = start;
        while (end < text.Length && char.IsDigit(text[end]))
            end++;

        string majorToken = text.Substring(start, end - start);
        return int.TryParse(majorToken, NumberStyles.Integer, CultureInfo.InvariantCulture, out major);
    }

    /// <inheritdoc />
    public MacFileDialogResult ShowOpenFileDialog(MacOpenFileOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        if (!PlatformInfo.IsLinux)
            return MacFileDialogResult.Cancelled;

        EnsureToolsProbed();

        if (ShouldAttemptXdgPortal() &&
            TryShowViaXdgPortal(
                methodName: "OpenFile",
                ownerHandle: options.OwnerHandle,
                title: options.Title,
                initialDirectory: options.InitialDirectory,
                suggestedFileName: null,
                allowMultiple: options.AllowMultiple,
                directoryOnly: false,
                filters: options.Filters,
                defaultExtension: null,
                out MacFileDialogResult portalResult))
        {
            return portalResult;
        }

        if (!string.IsNullOrEmpty(s_zenityPath))
        {
            IReadOnlyList<string> args = BuildZenityArgs(options);
            return ExecuteDialogProcess(s_zenityPath!, args, allowMultiple: options.AllowMultiple, defaultExtension: null);
        }

        if (!string.IsNullOrEmpty(s_kdialogPath))
        {
            IReadOnlyList<string> args = BuildKDialogArgs(options);
            return ExecuteDialogProcess(s_kdialogPath!, args, allowMultiple: options.AllowMultiple, defaultExtension: null);
        }

        return MacFileDialogResult.Cancelled;
    }

    /// <inheritdoc />
    public MacFileDialogResult ShowSaveFileDialog(MacSaveFileOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        if (!PlatformInfo.IsLinux)
            return MacFileDialogResult.Cancelled;

        EnsureToolsProbed();

        if (ShouldAttemptXdgPortal() &&
            TryShowViaXdgPortal(
                methodName: "SaveFile",
                ownerHandle: options.OwnerHandle,
                title: options.Title,
                initialDirectory: options.InitialDirectory,
                suggestedFileName: options.SuggestedFileName,
                allowMultiple: false,
                directoryOnly: false,
                filters: options.Filters,
                defaultExtension: options.DefaultExtension,
                out MacFileDialogResult portalResult))
        {
            return portalResult;
        }

        if (!string.IsNullOrEmpty(s_zenityPath))
        {
            bool includeConfirmOverwrite = ShouldTryZenityConfirmOverwrite();
            IReadOnlyList<string> args = BuildSaveOverwriteSafeArgs("zenity", options, includeConfirmOverwrite);
            MacFileDialogResult zenityResult = ExecuteDialogProcess(
                s_zenityPath!,
                args,
                allowMultiple: false,
                defaultExtension: options.DefaultExtension,
                out int exitCode,
                out string stderr);

            if (!zenityResult.Confirmed &&
                includeConfirmOverwrite &&
                IsZenityConfirmOverwriteRejected(exitCode, stderr))
            {
                // Zenity 4.0+ (GTK4 GtkFileDialog) always confirms overwrites natively and exits
                // with an option error if --confirm-overwrite is supplied; cache and retry cleanly.
                lock (s_probeSync)
                {
                    s_zenitySupportsConfirmOverwrite = false;
                    s_zenityKnownV4OrHigher = true;
                    s_zenityVersionProbed = true;
                }

                IReadOnlyList<string> retryArgs = BuildSaveOverwriteSafeArgs("zenity", options, includeZenityConfirmOverwrite: false);
                return ExecuteDialogProcess(s_zenityPath!, retryArgs, allowMultiple: false, defaultExtension: options.DefaultExtension);
            }

            return zenityResult;
        }

        if (!string.IsNullOrEmpty(s_kdialogPath))
        {
            IReadOnlyList<string> args = BuildSaveOverwriteSafeArgs("kdialog", options, includeZenityConfirmOverwrite: false);
            return ExecuteDialogProcess(s_kdialogPath!, args, allowMultiple: false, defaultExtension: options.DefaultExtension);
        }

        return MacFileDialogResult.Cancelled;
    }

    /// <inheritdoc />
    public MacFileDialogResult ShowFolderPickerDialog(MacFolderPickerOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        if (!PlatformInfo.IsLinux)
            return MacFileDialogResult.Cancelled;

        EnsureToolsProbed();

        if (ShouldAttemptXdgPortal() &&
            TryShowViaXdgPortal(
                methodName: "OpenFile",
                ownerHandle: options.OwnerHandle,
                title: options.Title,
                initialDirectory: options.InitialDirectory,
                suggestedFileName: null,
                allowMultiple: false,
                directoryOnly: true,
                filters: null,
                defaultExtension: null,
                out MacFileDialogResult portalResult))
        {
            return portalResult;
        }

        if (!string.IsNullOrEmpty(s_zenityPath))
        {
            IReadOnlyList<string> args = BuildZenityArgs(options);
            return ExecuteDialogProcess(s_zenityPath!, args, allowMultiple: false, defaultExtension: null);
        }

        if (!string.IsNullOrEmpty(s_kdialogPath))
        {
            IReadOnlyList<string> args = BuildKDialogArgs(options);
            return ExecuteDialogProcess(s_kdialogPath!, args, allowMultiple: false, defaultExtension: null);
        }

        return MacFileDialogResult.Cancelled;
    }

    /// <summary>
    /// Builds the GVariant <c>a{sv}</c> options dictionary passed to
    /// <c>org.freedesktop.portal.FileChooser.OpenFile</c> / <c>SaveFile</c>.
    /// </summary>
    public static string BuildXdgPortalOptionsVariant(
        string handleToken,
        bool allowMultiple,
        bool directoryOnly,
        string? initialDirectory,
        string? suggestedFileName,
        string? defaultExtension,
        IReadOnlyList<MacFileDialogFilter>? filters)
    {
        string safeToken = string.IsNullOrWhiteSpace(handleToken) ? "macui_req" : SanitizeArgValue(handleToken);
        var entries = new List<string>(6)
        {
            $"'handle_token': <'{EscapeGVariantSingleQuoted(safeToken)}'>",
            "'modal': <true>"
        };

        if (directoryOnly)
            entries.Add("'directory': <true>");
        else if (allowMultiple)
            entries.Add("'multiple': <true>");

        if (!string.IsNullOrWhiteSpace(suggestedFileName))
        {
            string name = SanitizeArgValue(suggestedFileName!.Trim());
            if (!string.IsNullOrWhiteSpace(defaultExtension))
                name = EnsureDefaultExtension(name, defaultExtension!);
            if (name.Length > 0)
                entries.Add($"'current_name': <'{EscapeGVariantSingleQuoted(name)}'>");
        }

        if (!string.IsNullOrWhiteSpace(initialDirectory))
        {
            string cleanDir = SanitizeArgValue(initialDirectory!.Trim());
            if (cleanDir.Length > 0)
                entries.Add($"'current_folder': <{FormatGVariantNullTerminatedBytes(cleanDir)}>");
        }

        if (!directoryOnly && filters != null && filters.Count > 0)
        {
            string? filterVariant = FormatXdgPortalFiltersVariant(filters);
            if (!string.IsNullOrEmpty(filterVariant))
                entries.Add($"'filters': <{filterVariant}>");
        }

        return "{" + string.Join(", ", entries) + "}";
    }

    /// <summary>
    /// Parses a <c>gdbus monitor</c> signal line emitted by <c>org.freedesktop.portal.Request.Response</c>,
    /// extracting the portal response code (<c>0</c> = OK, <c>1</c> = Cancel, <c>2</c> = Ended) and
    /// decoding all returned <c>file://</c> URIs into local filesystem paths.
    /// </summary>
    public static bool TryParseXdgPortalResponse(
        string? responseText,
        out int responseCode,
        out IReadOnlyList<string> paths)
    {
        responseCode = -1;
        paths = Array.Empty<string>();

        if (string.IsNullOrWhiteSpace(responseText))
            return false;

        string text = responseText!;
        int tupleStart = -1;
        int respMarker = text.IndexOf("Request.Response", StringComparison.Ordinal);
        if (respMarker >= 0)
            tupleStart = text.IndexOf('(', respMarker);
        else
            tupleStart = text.IndexOf('(');

        if (tupleStart < 0)
            return false;

        int pos = tupleStart + 1;
        while (pos < text.Length && char.IsWhiteSpace(text[pos]))
            pos++;

        if (pos + 6 <= text.Length &&
            string.Compare(text, pos, "uint32", 0, 6, StringComparison.OrdinalIgnoreCase) == 0)
        {
            pos += 6;
            while (pos < text.Length && char.IsWhiteSpace(text[pos]))
                pos++;
        }

        int numStart = pos;
        while (pos < text.Length && char.IsDigit(text[pos]))
            pos++;

        if (pos == numStart)
            return false;

        if (!int.TryParse(text.Substring(numStart, pos - numStart), NumberStyles.Integer, CultureInfo.InvariantCulture, out responseCode))
            return false;

        if (responseCode != 0)
        {
            paths = Array.Empty<string>();
            return true;
        }

        int urisIdx = text.IndexOf("'uris'", pos, StringComparison.OrdinalIgnoreCase);
        if (urisIdx < 0)
            urisIdx = text.IndexOf("\"uris\"", pos, StringComparison.OrdinalIgnoreCase);
        if (urisIdx < 0)
            return true;

        int arrayStart = text.IndexOf('[', urisIdx);
        if (arrayStart < 0)
            return true;

        var decodedPaths = new List<string>();
        int cursor = arrayStart + 1;
        while (cursor < text.Length)
        {
            char c = text[cursor];
            if (c == ']')
                break;

            if (c == '\'' || c == '"')
            {
                char quote = c;
                cursor++;
                var literal = new StringBuilder();
                while (cursor < text.Length)
                {
                    char ch = text[cursor++];
                    if (ch == '\\' && cursor < text.Length)
                    {
                        literal.Append(text[cursor++]);
                        continue;
                    }

                    if (ch == quote)
                        break;

                    literal.Append(ch);
                }

                string? decoded = DecodeSingleFileUri(literal.ToString().Trim());
                if (!string.IsNullOrEmpty(decoded))
                    decodedPaths.Add(decoded!);
            }
            else
            {
                cursor++;
            }
        }

        paths = decodedPaths;
        return true;
    }

    /// <summary>
    /// Extracts and decodes all <c>file://</c> URIs from XDG Desktop Portal
    /// <c>org.freedesktop.portal.Request.Response</c> monitor output (supporting both
    /// <c>gdbus monitor</c> single-line GVariant tuples and <c>dbus-monitor</c> multi-line
    /// signal dumps), performing UTF-8 percent-decoding for spaces, CJK, and Unicode paths.
    /// Returns an empty list when the response indicates cancellation/failure (non-zero response code)
    /// or contains no valid <c>file://</c> URIs.
    /// </summary>
    public static IReadOnlyList<string> ParsePortalResponseUris(string? dbusMonitorOutput)
    {
        if (string.IsNullOrWhiteSpace(dbusMonitorOutput))
            return Array.Empty<string>();

        string text = dbusMonitorOutput!;

        // 1. gdbus monitor format:
        //    /org/freedesktop/portal/desktop/request/...: org.freedesktop.portal.Request.Response (uint32 0, {'uris': <['file:///...']>})
        int gdbusMarker = text.IndexOf("Request.Response", StringComparison.Ordinal);
        if (gdbusMarker >= 0)
        {
            int gdbusTupleStart = text.IndexOf('(', gdbusMarker);
            if (gdbusTupleStart >= 0 &&
                TryReadResponseCodeAfterTupleOpen(text, gdbusTupleStart, out int gdbusCode, out int afterGdbusCodePos))
            {
                if (gdbusCode != 0)
                    return Array.Empty<string>();

                return ExtractPortalFileUrisFromDictionary(text, afterGdbusCodePos, text.Length);
            }

            return Array.Empty<string>();
        }

        // 2. dbus-monitor multi-line signal format:
        //    signal ... interface=org.freedesktop.portal.Request; member=Response
        //       uint32 0
        //       array [ dict entry( string "uris" variant array [ string "file:///..." ] ) ]
        int dbusMemberIdx = FindDbusMonitorResponseMarker(text);
        if (dbusMemberIdx >= 0)
            return ParseDbusMonitorResponseSection(text, dbusMemberIdx);

        // 3. Standalone gdbus tuple without signal header:
        //    (uint32 0, {'uris': <['file:///...']>})
        int tupleStart = text.IndexOf('(');
        if (tupleStart >= 0 &&
            TryReadResponseCodeAfterTupleOpen(text, tupleStart, out int standaloneCode, out int afterCodePos))
        {
            if (standaloneCode != 0)
                return Array.Empty<string>();

            return ExtractPortalFileUrisFromDictionary(text, afterCodePos, text.Length);
        }

        // 4. Partial Response fragment containing a 'uris' / "uris" array.
        int urisKeyIdx = FindUrisKeyIndex(text, 0, text.Length);
        if (urisKeyIdx >= 0)
        {
            if (TryReadFirstUint32Value(text, 0, urisKeyIdx, out int prefixCode) && prefixCode != 0)
                return Array.Empty<string>();

            return ExtractPortalFileUrisFromDictionary(text, urisKeyIdx, text.Length);
        }

        return Array.Empty<string>();
    }

    /// <summary>
    /// Builds save-file dialog CLI arguments for the specified Linux dialog tool (<c>zenity</c> or
    /// <c>kdialog</c>) while preserving native overwrite confirmation and ensuring silent-clobber
    /// flags (such as <c>--overwrite</c>) are never emitted.
    /// </summary>
    /// <param name="toolName">Dialog binary name or path (e.g. <c>zenity</c>, <c>/usr/bin/zenity</c>, or <c>kdialog</c>).</param>
    /// <param name="options">Save-file dialog options.</param>
    /// <param name="includeZenityConfirmOverwrite">
    /// Whether to include <c>--confirm-overwrite</c> when targeting <c>zenity</c> (<see langword="true"/>
    /// for Zenity 3.x; <see langword="false"/> for Zenity 4.0+ where GTK4 <c>GtkFileDialog</c> always
    /// confirms overwrites natively and rejects <c>--confirm-overwrite</c>).
    /// </param>
    /// <returns>
    /// Safe argument list for <paramref name="toolName"/>, or an empty list when <paramref name="toolName"/>
    /// is empty or unrecognized.
    /// </returns>
    public static IReadOnlyList<string> BuildSaveOverwriteSafeArgs(
        string toolName,
        MacSaveFileOptions options,
        bool includeZenityConfirmOverwrite)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        if (string.IsNullOrWhiteSpace(toolName))
            return Array.Empty<string>();

        string trimmed = toolName.Trim();
        int lastSep = trimmed.LastIndexOfAny(PathSeparators);
        string binaryName = lastSep >= 0 ? trimmed.Substring(lastSep + 1) : trimmed;

        IReadOnlyList<string> rawArgs;
        if (string.Equals(binaryName, "zenity", StringComparison.OrdinalIgnoreCase))
        {
            rawArgs = BuildZenityArgs(options, includeConfirmOverwrite: includeZenityConfirmOverwrite);
        }
        else if (string.Equals(binaryName, "kdialog", StringComparison.OrdinalIgnoreCase))
        {
            rawArgs = BuildKDialogArgs(options);
        }
        else
        {
            return Array.Empty<string>();
        }

        // Defensive invariant: never pass silent-clobber / skip-overwrite-confirmation flags.
        for (int i = 0; i < rawArgs.Count; i++)
        {
            if (IsSilentOverwriteFlag(rawArgs[i]))
            {
                var filtered = new List<string>(rawArgs.Count - 1);
                for (int j = 0; j < rawArgs.Count; j++)
                {
                    if (!IsSilentOverwriteFlag(rawArgs[j]))
                        filtered.Add(rawArgs[j]);
                }
                return filtered;
            }
        }

        return rawArgs;
    }

    /// <summary>
    /// Builds safe <c>zenity</c> command-line arguments for an open-file dialog.
    /// </summary>
    public static IReadOnlyList<string> BuildZenityArgs(MacOpenFileOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        var args = new List<string>
        {
            "--file-selection"
        };

        if (!string.IsNullOrWhiteSpace(options.Title))
            args.Add("--title=" + SanitizeArgValue(options.Title!));

        // Do NOT pass --attach=<XID> to Zenity: Zenity 4.0+ (Ubuntu 24.04 / Fedora 40+)
        // removed --attach and exits immediately with an unknown-option error if supplied.

        if (options.AllowMultiple)
        {
            args.Add("--multiple");
            args.Add("--separator=\n");
        }

        string? initialDir = NormalizeDirectoryForZenity(options.InitialDirectory);
        if (!string.IsNullOrEmpty(initialDir))
            args.Add("--filename=" + initialDir!);

        AppendZenityFilters(args, options.Filters);
        return args;
    }

    /// <summary>
    /// Builds safe <c>zenity</c> command-line arguments for a save-file dialog (legacy signature preserving
    /// <c>--confirm-overwrite</c>; runtime invocations use <see cref="BuildZenityArgs(MacSaveFileOptions, bool)"/>
    /// gated by <see cref="SupportsZenityConfirmOverwrite"/> for Zenity 4.0+ compatibility).
    /// </summary>
    public static IReadOnlyList<string> BuildZenityArgs(MacSaveFileOptions options)
    {
        return BuildZenityArgs(options, includeConfirmOverwrite: true);
    }

    /// <summary>
    /// Builds safe <c>zenity</c> command-line arguments for a save-file dialog, conditionally including
    /// <c>--confirm-overwrite</c> only when <paramref name="includeConfirmOverwrite"/> is <see langword="true"/>
    /// (Zenity 3.x; Zenity 4.0+ removed the flag and exits with an option error if passed).
    /// </summary>
    public static IReadOnlyList<string> BuildZenityArgs(MacSaveFileOptions options, bool includeConfirmOverwrite)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        var args = new List<string>
        {
            "--file-selection",
            "--save"
        };

        if (includeConfirmOverwrite)
            args.Add("--confirm-overwrite");

        if (!string.IsNullOrWhiteSpace(options.Title))
            args.Add("--title=" + SanitizeArgValue(options.Title!));

        // Do NOT pass --attach=<XID> to Zenity (removed in Zenity 4.0+).

        string? saveTarget = BuildInitialSavePath(options.InitialDirectory, options.SuggestedFileName, options.DefaultExtension);
        if (!string.IsNullOrEmpty(saveTarget))
            args.Add("--filename=" + saveTarget!);

        AppendZenityFilters(args, options.Filters);
        return args;
    }

    /// <summary>
    /// Builds safe <c>zenity</c> command-line arguments for a folder-picker dialog.
    /// </summary>
    public static IReadOnlyList<string> BuildZenityArgs(MacFolderPickerOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        var args = new List<string>
        {
            "--file-selection",
            "--directory"
        };

        if (!string.IsNullOrWhiteSpace(options.Title))
            args.Add("--title=" + SanitizeArgValue(options.Title!));

        // Do NOT pass --attach=<XID> to Zenity (removed in Zenity 4.0+).

        string? initialDir = NormalizeDirectoryForZenity(options.InitialDirectory);
        if (!string.IsNullOrEmpty(initialDir))
            args.Add("--filename=" + initialDir!);

        return args;
    }

    /// <summary>
    /// Builds safe <c>kdialog</c> command-line arguments for an open-file dialog.
    /// </summary>
    public static IReadOnlyList<string> BuildKDialogArgs(MacOpenFileOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        var args = new List<string>();
        if (!string.IsNullOrWhiteSpace(options.Title))
        {
            args.Add("--title");
            args.Add(SanitizeArgValue(options.Title!));
        }

        if (options.OwnerHandle != IntPtr.Zero && !IsWaylandOwnerHandle(options.OwnerHandle))
        {
            args.Add("--attach");
            args.Add(FormatOwnerHandle(options.OwnerHandle));
        }

        if (options.AllowMultiple)
        {
            args.Add("--multiple");
            args.Add("--separate-output");
        }

        args.Add("--getopenfilename");

        string startDir = !string.IsNullOrWhiteSpace(options.InitialDirectory)
            ? SanitizeArgValue(options.InitialDirectory!.Trim())
            : ".";
        args.Add(startDir);

        string? filterSpec = BuildKDialogFilterSpec(options.Filters);
        if (!string.IsNullOrEmpty(filterSpec))
            args.Add(filterSpec!);

        return args;
    }

    /// <summary>
    /// Builds safe <c>kdialog</c> command-line arguments for a save-file dialog.
    /// </summary>
    public static IReadOnlyList<string> BuildKDialogArgs(MacSaveFileOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        var args = new List<string>();
        if (!string.IsNullOrWhiteSpace(options.Title))
        {
            args.Add("--title");
            args.Add(SanitizeArgValue(options.Title!));
        }

        if (options.OwnerHandle != IntPtr.Zero && !IsWaylandOwnerHandle(options.OwnerHandle))
        {
            args.Add("--attach");
            args.Add(FormatOwnerHandle(options.OwnerHandle));
        }

        args.Add("--getsavefilename");

        string? saveTarget = BuildInitialSavePath(options.InitialDirectory, options.SuggestedFileName, options.DefaultExtension);
        args.Add(!string.IsNullOrEmpty(saveTarget) ? saveTarget! : ".");

        string? filterSpec = BuildKDialogFilterSpec(options.Filters);
        if (!string.IsNullOrEmpty(filterSpec))
            args.Add(filterSpec!);

        return args;
    }

    /// <summary>
    /// Builds safe <c>kdialog</c> command-line arguments for a folder-picker dialog.
    /// </summary>
    public static IReadOnlyList<string> BuildKDialogArgs(MacFolderPickerOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        var args = new List<string>();
        if (!string.IsNullOrWhiteSpace(options.Title))
        {
            args.Add("--title");
            args.Add(SanitizeArgValue(options.Title!));
        }

        if (options.OwnerHandle != IntPtr.Zero && !IsWaylandOwnerHandle(options.OwnerHandle))
        {
            args.Add("--attach");
            args.Add(FormatOwnerHandle(options.OwnerHandle));
        }

        args.Add("--getexistingdirectory");

        string startDir = !string.IsNullOrWhiteSpace(options.InitialDirectory)
            ? SanitizeArgValue(options.InitialDirectory!.Trim())
            : ".";
        args.Add(startDir);

        return args;
    }

    /// <summary>
    /// Parses newline-separated (<c>\n</c> / <c>\r\n</c>) file paths emitted by <c>zenity</c> or <c>kdialog</c>.
    /// </summary>
    public static IReadOnlyList<string> ParseNewlineSeparatedPaths(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return Array.Empty<string>();

        string[] lines = output!.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        var result = new List<string>(lines.Length);
        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.Length > 0)
                result.Add(trimmed);
        }

        return result;
    }

    /// <summary>
    /// Decodes an RFC-2483 / RFC-8089 <c>text/uri-list</c> payload containing <c>file://</c> URIs
    /// (with UTF-8 percent-decoding, comment filtering, and localhost authority normalization).
    /// </summary>
    public static IReadOnlyList<string> DecodeFileUriList(string? uriList)
    {
        if (string.IsNullOrWhiteSpace(uriList))
            return Array.Empty<string>();

        string[] lines = uriList!.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        var paths = new List<string>(lines.Length);

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line[0] == '#')
                continue;

            string? decoded = DecodeSingleFileUri(line);
            if (!string.IsNullOrEmpty(decoded))
                paths.Add(decoded!);
        }

        return paths;
    }

    /// <summary>
    /// Safely escapes a single argument for <see cref="ProcessStartInfo.Arguments"/> when
    /// <c>ArgumentList</c> is unavailable (.NET Framework 4.8).
    /// </summary>
    public static string EscapeProcessArgument(string argument)
    {
        string sanitized = SanitizeArgValue(argument ?? string.Empty);
        if (sanitized.Length == 0)
            return "\"\"";

        bool needsQuotes = false;
        for (int i = 0; i < sanitized.Length; i++)
        {
            char c = sanitized[i];
            if (char.IsWhiteSpace(c) || c == '"' || c == '\\' || c == '\'' || c == '$' || c == '`' || c == '|' || c == '&' || c == ';')
            {
                needsQuotes = true;
                break;
            }
        }

        if (!needsQuotes)
            return sanitized;

        var sb = new StringBuilder(sanitized.Length + 4);
        sb.Append('"');
        int backslashCount = 0;
        for (int i = 0; i < sanitized.Length; i++)
        {
            char c = sanitized[i];
            if (c == '\\')
            {
                backslashCount++;
            }
            else if (c == '"')
            {
                sb.Append('\\', backslashCount * 2 + 1);
                sb.Append('"');
                backslashCount = 0;
            }
            else
            {
                if (backslashCount > 0)
                {
                    sb.Append('\\', backslashCount);
                    backslashCount = 0;
                }
                sb.Append(c);
            }
        }

        if (backslashCount > 0)
            sb.Append('\\', backslashCount * 2);

        sb.Append('"');
        return sb.ToString();
    }

    private static bool ShouldAttemptXdgPortal()
    {
        if (!PlatformInfo.IsLinux)
            return false;

        EnsureToolsProbed();
        if (string.IsNullOrEmpty(s_gdbusPath))
            return false;

        return IsSandboxedEnvironment || ProbeXdgPortalAvailability();
    }

    private static bool ProbeXdgPortalAvailability()
    {
        if (!PlatformInfo.IsLinux)
            return false;

        EnsureToolsProbed();

        string? gdbusPath;
        lock (s_probeSync)
        {
            if (s_portalProbed)
                return s_portalAvailable;

            gdbusPath = s_gdbusPath;
            if (string.IsNullOrEmpty(gdbusPath))
            {
                s_portalProbed = true;
                s_portalAvailable = false;
                return false;
            }
        }

        bool available = false;
        if (RunProcessCaptureOutput(
                gdbusPath!,
                new[]
                {
                    "call",
                    "--session",
                    "--dest", "org.freedesktop.DBus",
                    "--object-path", "/org/freedesktop/DBus",
                    "--method", "org.freedesktop.DBus.NameHasOwner",
                    "org.freedesktop.portal.Desktop"
                },
                PortalProbeTimeoutMs,
                pumpUi: false,
                out int exitCode,
                out string stdout,
                out _) &&
            exitCode == 0 &&
            stdout.IndexOf("true", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            available = true;
        }

        lock (s_probeSync)
        {
            s_portalAvailable = available;
            s_portalProbed = true;
            return s_portalAvailable;
        }
    }

    private static bool TryShowViaXdgPortal(
        string methodName,
        IntPtr ownerHandle,
        string? title,
        string? initialDirectory,
        string? suggestedFileName,
        bool allowMultiple,
        bool directoryOnly,
        IReadOnlyList<MacFileDialogFilter>? filters,
        string? defaultExtension,
        out MacFileDialogResult result)
    {
        result = MacFileDialogResult.Cancelled;

        if (!PlatformInfo.IsLinux || string.IsNullOrEmpty(s_gdbusPath))
            return false;

        string gdbus = s_gdbusPath!;
        int pid;
        try { pid = Process.GetCurrentProcess().Id; } catch { pid = 1; }
        long seq = Interlocked.Increment(ref s_portalTokenCounter);
        string handleToken = $"macui_{pid}_{seq}";
        string parentWindow = ResolvePortalParentWindow(ownerHandle);
        string safeTitle = SanitizeArgValue(title ?? string.Empty);
        string optionsVariant = BuildXdgPortalOptionsVariant(
            handleToken,
            allowMultiple,
            directoryOnly,
            initialDirectory,
            suggestedFileName,
            defaultExtension,
            filters);

        Process? monitorProc = null;
        try
        {
            // Subscribe to org.freedesktop.portal.Desktop signals BEFORE issuing the FileChooser call
            // so fast Request.Response emissions are never missed.
            var monitorStartInfo = new ProcessStartInfo
            {
                FileName = gdbus,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };

            string[] monitorArgs =
            {
                "monitor",
                "--session",
                "--dest", "org.freedesktop.portal.Desktop"
            };
            ApplyProcessArguments(monitorStartInfo, monitorArgs);

            monitorProc = Process.Start(monitorStartInfo);
            if (monitorProc == null)
                return false;

            var signalSync = new object();
            string? expectedRequestPath = null;
            string? matchedResponseLine = null;
            var bufferedLines = new List<string>(4);
            int signalDisposed = 0;
            using var responseReceived = new ManualResetEventSlim(false);

            void TryMatchLineLocked(string line)
            {
                if (matchedResponseLine != null)
                    return;

                if (line.IndexOf("Request.Response", StringComparison.Ordinal) < 0)
                    return;

                bool pathMatches = !string.IsNullOrEmpty(expectedRequestPath)
                    ? line.IndexOf(expectedRequestPath!, StringComparison.Ordinal) >= 0
                    : line.IndexOf(handleToken, StringComparison.Ordinal) >= 0;

                if (pathMatches)
                {
                    matchedResponseLine = line;
                    if (Volatile.Read(ref signalDisposed) == 0)
                    {
                        try { responseReceived.Set(); } catch (ObjectDisposedException) { }
                    }
                }
            }

            try
            {
                monitorProc.OutputDataReceived += (_, e) =>
                {
                    if (e.Data == null)
                    {
                        if (Volatile.Read(ref signalDisposed) == 0)
                        {
                            try { responseReceived.Set(); } catch (ObjectDisposedException) { }
                        }
                        return;
                    }

                    if (e.Data.Length == 0)
                        return;

                    lock (signalSync)
                    {
                        if (matchedResponseLine != null)
                            return;

                        if (expectedRequestPath == null)
                            bufferedLines.Add(e.Data);

                        TryMatchLineLocked(e.Data);
                    }
                };
                monitorProc.ErrorDataReceived += (_, _) => { };
                monitorProc.BeginOutputReadLine();
                monitorProc.BeginErrorReadLine();

                // Brief yield so gdbus monitor installs its session-bus match rule before our call,
                // pumping the UI callback in short slices so the host window stays responsive.
                WaitDelayWithPump(25);

                string[] callArgs =
                {
                    "call",
                    "--session",
                    "--dest", "org.freedesktop.portal.Desktop",
                    "--object-path", "/org/freedesktop/portal/desktop",
                    "--method", "org.freedesktop.portal.FileChooser." + methodName,
                    parentWindow,
                    safeTitle,
                    optionsVariant
                };

                if (!RunProcessCaptureOutput(gdbus, callArgs, PortalCallTimeoutMs, pumpUi: true, out int callExitCode, out string callStdout, out _) ||
                    callExitCode != 0)
                {
                    return false;
                }

                string? requestPath = ExtractXdgPortalRequestPath(callStdout);
                lock (signalSync)
                {
                    expectedRequestPath = requestPath;
                    for (int i = 0; i < bufferedLines.Count && matchedResponseLine == null; i++)
                        TryMatchLineLocked(bufferedLines[i]);
                    bufferedLines.Clear();
                }

                if (!WaitEventWithPump(responseReceived, DefaultProcessTimeoutMs, CancellationToken.None))
                {
                    result = MacFileDialogResult.Cancelled;
                    return true;
                }

                string? finalLine;
                lock (signalSync)
                    finalLine = matchedResponseLine;

                if (!TryParseXdgPortalResponse(finalLine, out int responseCode, out IReadOnlyList<string> paths))
                {
                    result = MacFileDialogResult.Cancelled;
                    return true;
                }

                if (responseCode != 0 || paths.Count == 0)
                {
                    result = MacFileDialogResult.Cancelled;
                    return true;
                }

                if (!allowMultiple && paths.Count > 1)
                    paths = new[] { paths[0] };

                if (!string.IsNullOrWhiteSpace(defaultExtension) && paths.Count == 1)
                    paths = new[] { EnsureDefaultExtension(paths[0], defaultExtension!) };

                result = new MacFileDialogResult(true, paths);
                return true;
            }
            finally
            {
                Volatile.Write(ref signalDisposed, 1);
            }
        }
        catch
        {
            return false;
        }
        finally
        {
            if (monitorProc != null)
            {
                try
                {
                    if (!monitorProc.HasExited)
                        monitorProc.Kill();
                }
                catch
                {
                }

                try { monitorProc.Dispose(); } catch { }
            }
        }
    }

    private static string? ExtractXdgPortalRequestPath(string? callOutput)
    {
        if (string.IsNullOrWhiteSpace(callOutput))
            return null;

        string text = callOutput!;
        int pathStart = text.IndexOf("/org/freedesktop/portal/desktop/request/", StringComparison.Ordinal);
        if (pathStart < 0)
            return null;

        int pathEnd = pathStart;
        while (pathEnd < text.Length)
        {
            char c = text[pathEnd];
            if (c == '\'' || c == '"' || c == ',' || c == ')' || char.IsWhiteSpace(c))
                break;
            pathEnd++;
        }

        return pathEnd > pathStart ? text.Substring(pathStart, pathEnd - pathStart) : null;
    }

    /// <summary>
    /// Resolves the XDG Desktop Portal <c>parent_window</c> identifier for <paramref name="ownerHandle"/>.
    /// Returns <c>"wayland:&lt;exported_handle&gt;"</c> for native Wayland windows exported via
    /// <c>zxdg_exporter_v2</c> (<see cref="WaylandForeignExporter"/>), <c>"x11:&lt;hex&gt;"</c> for valid
    /// X11 windows, and <see cref="string.Empty"/> when <paramref name="ownerHandle"/> is zero, belongs to
    /// a Wayland compositor without <c>zxdg_exporter_v2</c> support, or cannot be safely classified.
    /// </summary>
    public static string ResolvePortalParentWindow(IntPtr ownerHandle)
    {
        if (ownerHandle == IntPtr.Zero)
            return string.Empty;

        bool isKnownWayland = LinuxPlatformHost.IsKnownWaylandWindowHandle(ownerHandle);
        bool isKnownX11 = !isKnownWayland && LinuxPlatformHost.IsKnownX11WindowHandle(ownerHandle);
        bool activeHostIsWayland = LinuxPlatformHost.ActiveHost?.IsWaylandActive == true;

        return ResolvePortalParentWindow(
            ownerHandle,
            isKnownX11Window: isKnownX11,
            isKnownWaylandWindow: isKnownWayland || (!isKnownX11 && activeHostIsWayland),
            displayEnv: Environment.GetEnvironmentVariable("DISPLAY"),
            waylandDisplayEnv: Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"),
            xdgSessionTypeEnv: Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"),
            waylandHandleResolver: ResolveWaylandExportedHandle);
    }

    /// <summary>
    /// Deterministically resolves the XDG Desktop Portal <c>parent_window</c> identifier from explicit
    /// window-handle classification, session environment variables, and an optional Wayland
    /// <c>zxdg_exporter_v2</c> handle resolver.
    /// </summary>
    public static string ResolvePortalParentWindow(
        IntPtr ownerHandle,
        bool isKnownX11Window,
        bool isKnownWaylandWindow,
        string? displayEnv,
        string? waylandDisplayEnv,
        string? xdgSessionTypeEnv,
        Func<IntPtr, string?>? waylandHandleResolver = null)
    {
        if (ownerHandle == IntPtr.Zero)
            return string.Empty;

        Func<IntPtr, string?> resolver = waylandHandleResolver ?? ResolveWaylandExportedHandle;

        if (isKnownWaylandWindow)
        {
            return WaylandProtocolExtensions.FormatPortalParentWindow(
                ownerHandle,
                /* isWaylandHandle: */ true,
                /* isX11Handle: */ false,
                resolver);
        }

        // If a non-empty zxdg_exporter_v2 handle is exported for this surface, attach it as
        // "wayland:<exported_handle>" even when DISPLAY is unset or host tracking was bypassed.
        string? exportedWaylandHandle = resolver(ownerHandle);
        if (!string.IsNullOrWhiteSpace(exportedWaylandHandle))
        {
            return WaylandProtocolExtensions.FormatPortalParentWindow(
                ownerHandle,
                /* isWaylandHandle: */ true,
                /* isX11Handle: */ false,
                _ => exportedWaylandHandle);
        }

        // X11 Window XIDs are strictly 32-bit unsigned CARD32 values; a 64-bit native pointer
        // (such as a Wayland wl_surface*) can never be a genuine X11 Window XID.
        ulong rawHandle = IntPtr.Size == 4
            ? unchecked((uint)ownerHandle.ToInt32())
            : unchecked((ulong)ownerHandle.ToInt64());
        if (rawHandle == 0UL || rawHandle > uint.MaxValue)
            return string.Empty;

        if (isKnownX11Window)
        {
            return WaylandProtocolExtensions.FormatPortalParentWindow(
                ownerHandle,
                /* isWaylandHandle: */ false,
                /* isX11Handle: */ true,
                null);
        }

        if (string.IsNullOrWhiteSpace(displayEnv))
            return string.Empty;

        // Never format an unverified handle as "x11:<hex>" when running inside a Wayland session
        // (even if DISPLAY is set for XWayland), because a Wayland wl_surface* would be rejected
        // or misparented.
        bool isWaylandSession =
            !string.IsNullOrWhiteSpace(waylandDisplayEnv) ||
            string.Equals(xdgSessionTypeEnv?.Trim(), "wayland", StringComparison.OrdinalIgnoreCase);
        if (isWaylandSession)
            return string.Empty;

        return WaylandProtocolExtensions.FormatPortalParentWindow(
            ownerHandle,
            /* isWaylandHandle: */ false,
            /* isX11Handle: */ true,
            null);
    }

    internal static string FormatXdgPortalParentWindow(IntPtr ownerHandle)
    {
        return ResolvePortalParentWindow(ownerHandle);
    }

    internal static string FormatXdgPortalParentWindow(
        IntPtr ownerHandle,
        bool isKnownX11Window,
        bool isKnownWaylandWindow,
        string? displayEnv,
        string? waylandDisplayEnv,
        string? xdgSessionTypeEnv)
    {
        return ResolvePortalParentWindow(
            ownerHandle,
            isKnownX11Window,
            isKnownWaylandWindow,
            displayEnv,
            waylandDisplayEnv,
            xdgSessionTypeEnv,
            waylandHandleResolver: ResolveWaylandExportedHandle);
    }

    private static bool IsWaylandOwnerHandle(IntPtr ownerHandle)
    {
        if (ownerHandle == IntPtr.Zero)
            return false;

        if (LinuxPlatformHost.IsKnownWaylandWindowHandle(ownerHandle))
            return true;

        return !string.IsNullOrWhiteSpace(WaylandForeignExporter.TryResolveExportedHandle(ownerHandle));
    }

    private static string? ResolveWaylandExportedHandle(IntPtr surfaceHandle)
    {
        return WaylandForeignExporter.TryResolveExportedHandle(surfaceHandle);
    }

    private static string EscapeGVariantSingleQuoted(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var sb = new StringBuilder(value.Length + 4);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c == '\\' || c == '\'')
                sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static string FormatGVariantNullTerminatedBytes(string path)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(path);
        var sb = new StringBuilder(utf8.Length * 6 + 16);
        sb.Append("@ay [");
        for (int i = 0; i < utf8.Length; i++)
        {
            if (i > 0)
                sb.Append(", ");
            sb.Append("0x");
            sb.Append(utf8[i].ToString("x2", CultureInfo.InvariantCulture));
        }

        if (utf8.Length > 0)
            sb.Append(", ");
        sb.Append("0x00]");
        return sb.ToString();
    }

    private static string? FormatXdgPortalFiltersVariant(IReadOnlyList<MacFileDialogFilter> filters)
    {
        var filterItems = new List<string>(filters.Count);
        for (int i = 0; i < filters.Count; i++)
        {
            MacFileDialogFilter filter = filters[i];
            if (filter == null)
                continue;

            string globs = FormatGlobs(filter.Extensions);
            string[] tokens = globs.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
                tokens = new[] { "*" };

            var rules = new List<string>(tokens.Length);
            for (int j = 0; j < tokens.Length; j++)
                rules.Add($"(uint32 0, '{EscapeGVariantSingleQuoted(tokens[j])}')");

            string safeName = EscapeGVariantSingleQuoted(SanitizeArgValue(filter.Name));
            filterItems.Add($"('{safeName}', [{string.Join(", ", rules)}])");
        }

        return filterItems.Count > 0 ? "@a(sa(us)) [" + string.Join(", ", filterItems) + "]" : null;
    }

    private static void ApplyProcessArguments(ProcessStartInfo startInfo, IReadOnlyList<string> args)
    {
#if NET5_0_OR_GREATER
        for (int i = 0; i < args.Count; i++)
            startInfo.ArgumentList.Add(args[i]);
#else
        var joined = new StringBuilder();
        for (int i = 0; i < args.Count; i++)
        {
            if (i > 0)
                joined.Append(' ');
            joined.Append(EscapeProcessArgument(args[i]));
        }
        startInfo.Arguments = joined.ToString();
#endif
    }

    private static MacFileDialogResult ExecuteDialogProcess(
        string executablePath,
        IReadOnlyList<string> args,
        bool allowMultiple,
        string? defaultExtension)
    {
        return ExecuteDialogProcess(executablePath, args, allowMultiple, defaultExtension, out _, out _);
    }

    private static MacFileDialogResult ExecuteDialogProcess(
        string executablePath,
        IReadOnlyList<string> args,
        bool allowMultiple,
        string? defaultExtension,
        out int exitCode,
        out string stderr)
    {
        if (!RunProcessCaptureOutput(executablePath, args, DefaultProcessTimeoutMs, pumpUi: true, out exitCode, out string stdout, out stderr) ||
            exitCode != 0)
        {
            return MacFileDialogResult.Cancelled;
        }

        IReadOnlyList<string> paths = ParseNewlineSeparatedPaths(stdout);
        if (paths.Count == 0)
            return MacFileDialogResult.Cancelled;

        if (!allowMultiple && paths.Count > 1)
            paths = new[] { paths[0] };

        if (!string.IsNullOrWhiteSpace(defaultExtension) && paths.Count == 1)
        {
            string chosen = EnsureDefaultExtension(paths[0], defaultExtension!);
            paths = new[] { chosen };
        }

        return new MacFileDialogResult(true, paths);
    }

    private static bool RunProcessCaptureOutput(
        string executablePath,
        IReadOnlyList<string> args,
        int timeoutMs,
        bool pumpUi,
        out int exitCode,
        out string stdout,
        out string stderr,
        CancellationToken cancellationToken = default)
    {
        exitCode = -1;
        stdout = string.Empty;
        stderr = string.Empty;

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            ApplyProcessArguments(startInfo, args);

            using Process? proc = Process.Start(startInfo);
            if (proc == null)
                return false;

            var stdoutLock = new object();
            var stderrLock = new object();
            var stdoutBuilder = new StringBuilder();
            var stderrBuilder = new StringBuilder();
            int completedDisposed = 0;
            int pendingStreams = 2;
            using var streamsCompleted = new ManualResetEventSlim(false);

            try
            {
                // Read BOTH stdout and stderr asynchronously BEFORE waiting so a hung child
                // process can never block ReadToEnd() past the configured timeout.
                proc.OutputDataReceived += (_, e) =>
                {
                    if (e.Data == null)
                    {
                        if (Interlocked.Decrement(ref pendingStreams) == 0 && Volatile.Read(ref completedDisposed) == 0)
                        {
                            try { streamsCompleted.Set(); } catch (ObjectDisposedException) { }
                        }
                        return;
                    }

                    lock (stdoutLock)
                    {
                        if (stdoutBuilder.Length > 0)
                            stdoutBuilder.Append('\n');
                        stdoutBuilder.Append(e.Data);
                    }
                };
                proc.ErrorDataReceived += (_, e) =>
                {
                    if (e.Data == null)
                    {
                        if (Interlocked.Decrement(ref pendingStreams) == 0 && Volatile.Read(ref completedDisposed) == 0)
                        {
                            try { streamsCompleted.Set(); } catch (ObjectDisposedException) { }
                        }
                        return;
                    }

                    lock (stderrLock)
                    {
                        if (stderrBuilder.Length > 0)
                            stderrBuilder.Append('\n');
                        stderrBuilder.Append(e.Data);
                    }
                };

                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                if (!WaitProcessExitWithPump(proc, timeoutMs, pumpUi, cancellationToken))
                {
                    try { proc.Kill(); } catch { }
                    try { proc.CancelOutputRead(); } catch { }
                    try { proc.CancelErrorRead(); } catch { }
                    return false;
                }

                // Wait briefly for async stdout/stderr EOF after process exit (bounded so inherited pipes never hang).
                if (pumpUi)
                    WaitEventWithPump(streamsCompleted, StdoutDrainGraceMs, cancellationToken);
                else
                    streamsCompleted.Wait(StdoutDrainGraceMs);

                exitCode = proc.ExitCode;

                lock (stdoutLock)
                    stdout = stdoutBuilder.ToString();
                lock (stderrLock)
                    stderr = stderrBuilder.ToString();

                return true;
            }
            finally
            {
                Volatile.Write(ref completedDisposed, 1);
            }
        }
        catch
        {
            return false;
        }
    }

    private static bool WaitProcessExitWithPump(
        Process proc,
        int timeoutMs,
        bool pumpUi,
        CancellationToken cancellationToken)
    {
        if (!pumpUi && !cancellationToken.CanBeCanceled)
            return proc.WaitForExit(timeoutMs);

        Stopwatch? stopwatch = timeoutMs >= 0 ? Stopwatch.StartNew() : null;
        while (true)
        {
            if (cancellationToken.IsCancellationRequested)
                return false;

            int sliceMs = ModalWaitPumpSliceMs;
            if (stopwatch != null)
            {
                long remainingMs = timeoutMs - stopwatch.ElapsedMilliseconds;
                if (remainingMs <= 0)
                {
                    try { return proc.HasExited; }
                    catch { return false; }
                }

                if (remainingMs < sliceMs)
                    sliceMs = (int)remainingMs;
            }

            if (proc.WaitForExit(sliceMs))
                return true;

            if (pumpUi)
                InvokePortalWaitPumpSafe();
        }
    }

    private static bool WaitEventWithPump(
        ManualResetEventSlim waitHandle,
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        if (waitHandle.IsSet)
            return true;

        Stopwatch? stopwatch = timeoutMs >= 0 ? Stopwatch.StartNew() : null;
        while (true)
        {
            if (cancellationToken.IsCancellationRequested)
                return false;

            int sliceMs = ModalWaitPumpSliceMs;
            if (stopwatch != null)
            {
                long remainingMs = timeoutMs - stopwatch.ElapsedMilliseconds;
                if (remainingMs <= 0)
                    return waitHandle.IsSet;

                if (remainingMs < sliceMs)
                    sliceMs = (int)remainingMs;
            }

            bool signaled;
            if (cancellationToken.CanBeCanceled)
            {
                try
                {
                    signaled = waitHandle.Wait(sliceMs, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
            }
            else
            {
                signaled = waitHandle.Wait(sliceMs);
            }

            if (signaled)
                return true;

            InvokePortalWaitPumpSafe();
        }
    }

    private static void WaitDelayWithPump(int delayMs)
    {
        if (delayMs <= 0)
            return;

        Stopwatch stopwatch = Stopwatch.StartNew();
        while (true)
        {
            long remainingMs = delayMs - stopwatch.ElapsedMilliseconds;
            if (remainingMs <= 0)
                break;

            int sliceMs = remainingMs < ModalWaitPumpSliceMs ? (int)remainingMs : ModalWaitPumpSliceMs;
            Thread.Sleep(sliceMs);
            InvokePortalWaitPumpSafe();
        }
    }

    private static void InvokePortalWaitPumpSafe()
    {
        Action? callback = s_portalWaitPumpCallback;
        if (callback == null)
            return;

        try
        {
            callback();
        }
        catch
        {
            // Never allow an event-pump callback failure to interrupt an active native modal dialog wait.
        }
    }

    private static bool ShouldTryZenityConfirmOverwrite()
    {
        if (SupportsZenityConfirmOverwrite())
            return true;

        lock (s_probeSync)
            return !s_zenityKnownV4OrHigher;
    }

    internal static bool IsZenityConfirmOverwriteRejected(int exitCode, string? stderr)
    {
        if (exitCode == 0 || string.IsNullOrWhiteSpace(stderr))
            return false;

        string err = stderr!;
        if (err.IndexOf("--confirm-overwrite", StringComparison.OrdinalIgnoreCase) >= 0)
            return true;

        return err.IndexOf("This option is not available", StringComparison.OrdinalIgnoreCase) >= 0 ||
               err.IndexOf("Unknown option", StringComparison.OrdinalIgnoreCase) >= 0 ||
               err.IndexOf("Unrecognized option", StringComparison.OrdinalIgnoreCase) >= 0 ||
               err.IndexOf("invalid option", StringComparison.OrdinalIgnoreCase) >= 0 ||
               err.IndexOf("Please see --help for all possible usages", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsSilentOverwriteFlag(string arg)
    {
        return string.Equals(arg, "--overwrite", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(arg, "--force-overwrite", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(arg, "--dontconfirmoverwrite", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(arg, "--no-confirm-overwrite", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryReadResponseCodeAfterTupleOpen(
        string text,
        int tupleStart,
        out int responseCode,
        out int afterCodePos)
    {
        responseCode = -1;
        afterCodePos = tupleStart + 1;

        int pos = tupleStart + 1;
        while (pos < text.Length && char.IsWhiteSpace(text[pos]))
            pos++;

        if (pos + 6 <= text.Length &&
            string.Compare(text, pos, "uint32", 0, 6, StringComparison.OrdinalIgnoreCase) == 0 &&
            (pos + 6 == text.Length || !char.IsLetterOrDigit(text[pos + 6])))
        {
            pos += 6;
            while (pos < text.Length && char.IsWhiteSpace(text[pos]))
                pos++;
        }

        int numStart = pos;
        while (pos < text.Length && char.IsDigit(text[pos]))
            pos++;

        if (pos == numStart)
            return false;

        if (!int.TryParse(text.Substring(numStart, pos - numStart), NumberStyles.Integer, CultureInfo.InvariantCulture, out responseCode))
            return false;

        afterCodePos = pos;
        return true;
    }

    private static int FindDbusMonitorResponseMarker(string text)
    {
        int searchPos = 0;
        int firstAny = -1;
        while (searchPos < text.Length)
        {
            int idx = text.IndexOf("member=Response", searchPos, StringComparison.Ordinal);
            if (idx < 0)
                break;

            if (firstAny < 0)
                firstAny = idx;

            int lineStart = text.LastIndexOf('\n', idx);
            lineStart = lineStart < 0 ? 0 : lineStart + 1;
            if (text.IndexOf("org.freedesktop.portal.Request", lineStart, idx - lineStart, StringComparison.Ordinal) >= 0)
                return idx;

            searchPos = idx + "member=Response".Length;
        }

        return firstAny;
    }

    private static IReadOnlyList<string> ParseDbusMonitorResponseSection(string text, int dbusMemberIdx)
    {
        int sectionEnd = FindNextDbusMessageStart(text, dbusMemberIdx);
        int urisIdx = FindUrisKeyIndex(text, dbusMemberIdx, sectionEnd);

        int codeSearchEnd = sectionEnd;
        int arrayIdx = text.IndexOf("array [", dbusMemberIdx, sectionEnd - dbusMemberIdx, StringComparison.Ordinal);
        if (arrayIdx >= 0 && arrayIdx < codeSearchEnd)
            codeSearchEnd = arrayIdx;
        int dictIdx = text.IndexOf("dict entry", dbusMemberIdx, sectionEnd - dbusMemberIdx, StringComparison.Ordinal);
        if (dictIdx >= 0 && dictIdx < codeSearchEnd)
            codeSearchEnd = dictIdx;
        if (urisIdx >= 0 && urisIdx < codeSearchEnd)
            codeSearchEnd = urisIdx;

        if (TryReadFirstUint32Value(text, dbusMemberIdx, codeSearchEnd, out int responseCode) && responseCode != 0)
            return Array.Empty<string>();

        if (urisIdx >= 0)
            return ExtractPortalFileUrisFromDictionary(text, urisIdx, sectionEnd);

        return ExtractQuotedFileUrisFromRange(text, dbusMemberIdx, sectionEnd);
    }

    private static int FindNextDbusMessageStart(string text, int afterIndex)
    {
        int pos = text.IndexOf('\n', afterIndex);
        while (pos >= 0 && pos + 1 < text.Length)
        {
            int lineStart = pos + 1;
            if (StartsWithAt(text, lineStart, "signal ") ||
                StartsWithAt(text, lineStart, "method call ") ||
                StartsWithAt(text, lineStart, "method return ") ||
                StartsWithAt(text, lineStart, "error "))
            {
                return lineStart;
            }

            pos = text.IndexOf('\n', lineStart);
        }

        return text.Length;
    }

    private static bool StartsWithAt(string text, int index, string prefix)
    {
        if (index < 0 || index + prefix.Length > text.Length)
            return false;

        return string.Compare(text, index, prefix, 0, prefix.Length, StringComparison.Ordinal) == 0;
    }

    private static int FindUrisKeyIndex(string text, int startIndex, int endIndex)
    {
        int count = endIndex - startIndex;
        if (count <= 0)
            return -1;

        int singleQuoted = text.IndexOf("'uris'", startIndex, count, StringComparison.OrdinalIgnoreCase);
        int doubleQuoted = text.IndexOf("\"uris\"", startIndex, count, StringComparison.OrdinalIgnoreCase);
        if (singleQuoted < 0) return doubleQuoted;
        if (doubleQuoted < 0) return singleQuoted;
        return Math.Min(singleQuoted, doubleQuoted);
    }

    private static bool TryReadFirstUint32Value(string text, int startIndex, int endIndex, out int value)
    {
        value = -1;
        int searchPos = startIndex;
        while (searchPos < endIndex)
        {
            int idx = text.IndexOf("uint32", searchPos, endIndex - searchPos, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
                return false;

            bool leftOk = idx == startIndex || !char.IsLetterOrDigit(text[idx - 1]);
            int pos = idx + 6;
            bool rightOk = pos < endIndex && char.IsWhiteSpace(text[pos]);
            if (leftOk && rightOk)
            {
                while (pos < endIndex && char.IsWhiteSpace(text[pos]))
                    pos++;

                int numStart = pos;
                while (pos < endIndex && char.IsDigit(text[pos]))
                    pos++;

                if (pos > numStart &&
                    int.TryParse(text.Substring(numStart, pos - numStart), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                {
                    return true;
                }
            }

            searchPos = idx + 6;
        }

        return false;
    }

    private static IReadOnlyList<string> ExtractPortalFileUrisFromDictionary(string text, int startIndex, int endIndex)
    {
        int urisIdx = FindUrisKeyIndex(text, startIndex, endIndex);
        if (urisIdx < 0)
            return Array.Empty<string>();

        int openBracket = text.IndexOf('[', urisIdx, endIndex - urisIdx);
        if (openBracket < 0)
            return Array.Empty<string>();

        return ExtractFileUrisFromBracketBlock(text, openBracket, endIndex);
    }

    private static IReadOnlyList<string> ExtractFileUrisFromBracketBlock(string text, int openBracketIndex, int endIndex)
    {
        var results = new List<string>();
        int cursor = openBracketIndex + 1;
        int depth = 1;

        while (cursor < endIndex && depth > 0)
        {
            char c = text[cursor];
            if (c == '\'' || c == '"')
            {
                string literal = ReadQuotedLiteral(text, ref cursor, endIndex);
                string? decoded = DecodeFileSchemeUri(literal);
                if (!string.IsNullOrEmpty(decoded))
                    results.Add(decoded!);
                continue;
            }

            if (c == '[')
                depth++;
            else if (c == ']')
                depth--;

            cursor++;
        }

        return results;
    }

    private static IReadOnlyList<string> ExtractQuotedFileUrisFromRange(string text, int startIndex, int endIndex)
    {
        var results = new List<string>();
        int cursor = startIndex;
        while (cursor < endIndex)
        {
            char c = text[cursor];
            if (c == '\'' || c == '"')
            {
                string literal = ReadQuotedLiteral(text, ref cursor, endIndex);
                string? decoded = DecodeFileSchemeUri(literal);
                if (!string.IsNullOrEmpty(decoded))
                    results.Add(decoded!);
                continue;
            }

            cursor++;
        }

        return results;
    }

    private static string ReadQuotedLiteral(string text, ref int cursor, int endIndex)
    {
        char quote = text[cursor++];
        var literal = new StringBuilder();
        while (cursor < endIndex)
        {
            char ch = text[cursor++];
            if (ch == '\\' && cursor < endIndex)
            {
                literal.Append(text[cursor++]);
                continue;
            }

            if (ch == quote)
                break;

            literal.Append(ch);
        }

        return literal.ToString();
    }

    private static string? DecodeFileSchemeUri(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        string trimmed = raw.Trim();
        if (!trimmed.StartsWith("file://", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("file:/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return DecodeSingleFileUri(trimmed);
    }

    private static string FormatOwnerHandle(IntPtr handle)
    {
        return IntPtr.Size == 4
            ? unchecked((uint)handle.ToInt32()).ToString(CultureInfo.InvariantCulture)
            : unchecked((ulong)handle.ToInt64()).ToString(CultureInfo.InvariantCulture);
    }

    private static void AppendZenityFilters(List<string> args, IReadOnlyList<MacFileDialogFilter>? filters)
    {
        if (filters == null || filters.Count == 0)
            return;

        for (int i = 0; i < filters.Count; i++)
        {
            MacFileDialogFilter filter = filters[i];
            if (filter == null)
                continue;

            string globs = FormatGlobs(filter.Extensions);
            string name = SanitizeArgValue(filter.Name).Replace('|', '/');
            args.Add($"--file-filter={name} | {globs}");
        }
    }

    private static string? BuildKDialogFilterSpec(IReadOnlyList<MacFileDialogFilter>? filters)
    {
        if (filters == null || filters.Count == 0)
            return null;

        var sb = new StringBuilder();
        for (int i = 0; i < filters.Count; i++)
        {
            MacFileDialogFilter filter = filters[i];
            if (filter == null)
                continue;

            if (sb.Length > 0)
                sb.Append('\n');

            string globs = FormatGlobs(filter.Extensions);
            string name = SanitizeArgValue(filter.Name);
            sb.Append(name);
            sb.Append(" (");
            sb.Append(globs);
            sb.Append(')');
        }

        return sb.Length > 0 ? sb.ToString() : null;
    }

    private static string FormatGlobs(IReadOnlyList<string>? extensions)
    {
        if (extensions == null || extensions.Count == 0)
            return "*";

        var globs = new List<string>(extensions.Count);
        for (int i = 0; i < extensions.Count; i++)
        {
            string raw = (extensions[i] ?? string.Empty).Trim();
            if (raw.Length == 0)
                continue;

            if (raw == "*" || raw == "*.*")
            {
                if (!globs.Contains("*"))
                    globs.Add("*");
                continue;
            }

            string normalized = raw;
            if (normalized.StartsWith("*.", StringComparison.Ordinal))
            {
                // Already in *.ext format
            }
            else if (normalized.StartsWith(".", StringComparison.Ordinal))
            {
                normalized = "*" + normalized;
            }
            else
            {
                normalized = "*." + normalized;
            }

            normalized = SanitizeArgValue(normalized);
            if (normalized.Length > 0 && !globs.Contains(normalized))
                globs.Add(normalized);
        }

        return globs.Count > 0 ? string.Join(" ", globs) : "*";
    }

    private static string? NormalizeDirectoryForZenity(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
            return null;

        string clean = SanitizeArgValue(directory!.Trim());
        if (clean.Length == 0)
            return null;

        return clean[clean.Length - 1] == '/' ? clean : clean + "/";
    }

    private static string? BuildInitialSavePath(string? initialDirectory, string? suggestedFileName, string? defaultExtension)
    {
        string? dir = string.IsNullOrWhiteSpace(initialDirectory) ? null : SanitizeArgValue(initialDirectory!.Trim());
        string? name = string.IsNullOrWhiteSpace(suggestedFileName) ? null : SanitizeArgValue(suggestedFileName!.Trim());

        if (!string.IsNullOrEmpty(name) && !string.IsNullOrWhiteSpace(defaultExtension))
            name = EnsureDefaultExtension(name!, defaultExtension!);

        if (!string.IsNullOrEmpty(dir) && !string.IsNullOrEmpty(name))
        {
            string trimmedDir = dir![dir.Length - 1] == '/' ? dir.Substring(0, dir.Length - 1) : dir;
            return trimmedDir + "/" + name;
        }

        if (!string.IsNullOrEmpty(dir))
            return dir![dir.Length - 1] == '/' ? dir : dir + "/";

        return name;
    }

    private static string EnsureDefaultExtension(string path, string defaultExtension)
    {
        string cleanExt = SanitizeArgValue(defaultExtension.Trim());
        while (cleanExt.StartsWith("*", StringComparison.Ordinal) || cleanExt.StartsWith(".", StringComparison.Ordinal))
            cleanExt = cleanExt.Substring(1);

        if (cleanExt.Length == 0)
            return path;

        string fileName = Path.GetFileName(path);
        if (!string.IsNullOrEmpty(fileName) && fileName.IndexOf('.') >= 0)
            return path;

        return path + "." + cleanExt;
    }

    private static string? DecodeSingleFileUri(string raw)
    {
        if (raw.StartsWith("/", StringComparison.Ordinal))
            return raw;

        string pathPart;
        if (raw.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            string remainder = raw.Substring("file://".Length);
            int queryOrFragment = FindUriTerminator(remainder);
            if (queryOrFragment >= 0)
                remainder = remainder.Substring(0, queryOrFragment);

            if (remainder.StartsWith("/", StringComparison.Ordinal))
            {
                // Empty authority: file:///home/user/file.txt -> /home/user/file.txt
                pathPart = remainder;
            }
            else
            {
                int firstSlash = remainder.IndexOf('/');
                if (firstSlash < 0)
                    return null;

                string authority = remainder.Substring(0, firstSlash);
                string rest = remainder.Substring(firstSlash);

                if (authority.Length == 0 ||
                    string.Equals(authority, "localhost", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(authority, Environment.MachineName, StringComparison.OrdinalIgnoreCase))
                {
                    pathPart = rest;
                }
                else
                {
                    // Preserve remote host authority as UNC-style //host/path
                    pathPart = "//" + authority + rest;
                }
            }
        }
        else if (raw.StartsWith("file:/", StringComparison.OrdinalIgnoreCase))
        {
            // RFC-8089 single-slash local file URI: file:/home/user/file.txt
            string remainder = raw.Substring("file:".Length);
            int queryOrFragment = FindUriTerminator(remainder);
            if (queryOrFragment >= 0)
                remainder = remainder.Substring(0, queryOrFragment);

            pathPart = remainder;
        }
        else
        {
            // Ignore non-file URI schemes such as http:// or mailto:
            return null;
        }

        string decoded = PercentDecodeUtf8(pathPart);
        return decoded.Length > 0 ? decoded : null;
    }

    private static int FindUriTerminator(string value)
    {
        int q = value.IndexOf('?');
        int h = value.IndexOf('#');
        if (q < 0) return h;
        if (h < 0) return q;
        return Math.Min(q, h);
    }

    private static string PercentDecodeUtf8(string input)
    {
        if (input.IndexOf('%') < 0)
            return input;

        var bytes = new List<byte>(input.Length);
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (c == '%' && i + 2 < input.Length)
            {
                int hi = ParseHexNibble(input[i + 1]);
                int lo = ParseHexNibble(input[i + 2]);
                if (hi >= 0 && lo >= 0)
                {
                    bytes.Add((byte)((hi << 4) | lo));
                    i += 2;
                    continue;
                }
            }

            if (c <= 0x7F)
            {
                bytes.Add((byte)c);
            }
            else
            {
                // Preserve already-decoded Unicode characters (including surrogate pairs).
                int charCount = (char.IsHighSurrogate(c) && i + 1 < input.Length && char.IsLowSurrogate(input[i + 1])) ? 2 : 1;
                byte[] encoded = Encoding.UTF8.GetBytes(input.Substring(i, charCount));
                for (int b = 0; b < encoded.Length; b++)
                    bytes.Add(encoded[b]);
                if (charCount == 2)
                    i++;
            }
        }

        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private static int ParseHexNibble(char c)
    {
        if (c >= '0' && c <= '9') return c - '0';
        if (c >= 'a' && c <= 'f') return c - 'a' + 10;
        if (c >= 'A' && c <= 'F') return c - 'A' + 10;
        return -1;
    }

    private static string SanitizeArgValue(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return value.IndexOf('\0') >= 0 ? value.Replace("\0", string.Empty) : value;
    }

    private static void EnsureToolsProbed()
    {
        if (!PlatformInfo.IsLinux)
            return;

        lock (s_probeSync)
        {
            if (s_toolsProbed)
                return;

            s_toolsProbed = true;
            s_gdbusPath = FindExecutableInPath("gdbus");
            s_zenityPath = FindExecutableInPath("zenity");
            s_kdialogPath = FindExecutableInPath("kdialog");
        }
    }

    internal static string? FindExecutableInPath(string binaryName)
    {
        if (string.IsNullOrWhiteSpace(binaryName))
            return null;

        try
        {
            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrWhiteSpace(pathEnv))
                return null;

            string[] dirs = pathEnv!.Split(Path.PathSeparator);
            for (int i = 0; i < dirs.Length; i++)
            {
                string dir = dirs[i].Trim();
                if (dir.Length == 0)
                    continue;

                string candidate = Path.Combine(dir, binaryName);
                if (File.Exists(candidate))
                    return candidate;
            }
        }
        catch
        {
            // Ignore filesystem/environment errors during PATH probing.
        }

        return null;
    }
}
