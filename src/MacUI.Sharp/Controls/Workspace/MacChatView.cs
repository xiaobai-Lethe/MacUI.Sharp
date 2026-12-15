using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Delivery lifecycle state for an outgoing message inside <see cref="MacChatView"/>.
/// </summary>
public enum MacChatMessageStatus
{
    Sending = 0,
    Sent = 1,
    Delivered = 2,
    Read = 3,
    Failed = 4
}

/// <summary>
/// Chat transcript message model rendered as an Apple Messages (iMessage) bubble in <see cref="MacChatView"/>.
/// </summary>
public sealed class MacChatMessage
{
    public MacChatMessage()
    {
    }

    public MacChatMessage(
        string id,
        string senderName,
        string content,
        DateTime timestamp,
        bool isOutgoing,
        MacChatMessageStatus status = MacChatMessageStatus.Delivered,
        MacColor? avatarColor = null,
        string? reactionEmoji = null)
    {
        Id = id ?? string.Empty;
        SenderName = senderName ?? string.Empty;
        Content = content ?? string.Empty;
        Timestamp = timestamp;
        IsOutgoing = isOutgoing;
        Status = status;
        AvatarColor = avatarColor;
        ReactionEmoji = reactionEmoji;
    }

    public string Id { get; set; } = string.Empty;
    public string SenderName { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public bool IsOutgoing { get; set; }
    public MacChatMessageStatus Status { get; set; } = MacChatMessageStatus.Delivered;
    public MacColor? AvatarColor { get; set; }
    public string? ReactionEmoji { get; set; }
}

/// <summary>
/// Authentic Apple Messages (iMessage) conversation view for macOS Sequoia and Liquid Glass,
/// featuring right-aligned accent gradient outgoing bubbles with curved tails and delivery captions,
/// left-aligned incoming bubbles with <see cref="MacAvatar"/> monograms, Tapback reaction badges,
/// centered timestamp separators, smooth wheel/overlay <see cref="MacScrollBar"/> scrolling,
/// and a bottom frosted pill composer bar with a circular accent up-arrow send button.
/// </summary>
public sealed class MacChatView : MacElement
{
    private const float InputBarHeight = 54f;
    private const float AvatarSize = 28f;
    private const float AvatarGap = 8f;
    private const float HorizontalFeedPadding = 16f;
    private const float BubbleCornerRadius = 18f;
    private const float BubblePadX = 13f;
    private const float BubblePadY = 8f;
    private const float TimestampHeight = 26f;
    private const float SenderCaptionHeight = 16f;
    private const float StatusCaptionHeight = 16f;
    private const float SendButtonSize = 28f;

    private readonly List<MacChatMessage> _messages = new();
    private readonly List<MessageLayoutItem> _layoutItems = new();
    private readonly Dictionary<MacChatMessage, MacAvatar> _avatarsByMessage = new();

    private readonly MacScrollBar _scrollBar;
    private readonly MacChatInputField _inputField;

    private bool _showAvatars = true;
    private bool _showTimestamps = true;
    private bool _showInputBar = true;
    private string _inputPlaceholder = "iMessage";
    private string _draftText = string.Empty;
    private string _outgoingSenderName = "Me";
    private float _scrollOffsetY;
    private float _maxScrollOffsetY;
    private float _contentExtentHeight;
    private bool _layoutDirty = true;
    private bool _suppressDraftSync;
    private bool _suppressChildLayoutInvalidation;
    private float _lastLayoutWidth = -1f;

    // Layout geometry
    private MacRect _viewportRect = MacRect.Empty;
    private MacRect _inputBarRect = MacRect.Empty;
    private MacRect _sendButtonRect = MacRect.Empty;

    // Pointer interaction state
    private int _hoveredMessageIndex = -1;
    private int _pressedMessageIndex = -1;
    private bool _isSendHovered;
    private bool _isSendPressed;

    public event Action<string>? MessageSent;
    public event Action<MacChatMessage>? MessageClicked;

    public MacChatView()
    {
        ClipToBounds = true;

        _scrollBar = new MacScrollBar();
        _scrollBar.OffsetChanged += OnScrollBarOffsetChanged;

        _inputField = new MacChatInputField(_inputPlaceholder)
        {
            Size = ControlSize.Regular
        };
        _inputField.TextChanged += text =>
        {
            if (_suppressDraftSync) return;
            _draftText = text ?? string.Empty;
            InvalidateVisual();
        };
        _inputField.Submitted += _ => SendDraft();

        AddChild(_scrollBar);
        AddChild(_inputField);
    }

    public IReadOnlyList<MacChatMessage> Messages => _messages;

    public bool ShowAvatars
    {
        get => _showAvatars;
        set
        {
            if (_showAvatars == value) return;
            _showAvatars = value;
            _layoutDirty = true;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool ShowTimestamps
    {
        get => _showTimestamps;
        set
        {
            if (_showTimestamps == value) return;
            _showTimestamps = value;
            _layoutDirty = true;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public bool ShowInputBar
    {
        get => _showInputBar;
        set
        {
            if (_showInputBar == value) return;
            _showInputBar = value;
            _inputField.IsVisible = value;
            _layoutDirty = true;
            if (!Bounds.IsEmpty)
                ArrangeOverride(Bounds);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string InputPlaceholder
    {
        get => _inputPlaceholder;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_inputPlaceholder, next, StringComparison.Ordinal)) return;
            _inputPlaceholder = next;
            _inputField.Placeholder = _inputPlaceholder;
            InvalidateVisual();
        }
    }

    public float ScrollOffsetY
    {
        get => _scrollOffsetY;
        set
        {
            EnsureLayoutComputed();
            float clamped = MathHelper.Clamp(value, 0f, _maxScrollOffsetY);
            if (MathHelper.Approximately(_scrollOffsetY, clamped))
                return;

            _scrollOffsetY = clamped;
            _scrollBar.Offset = _scrollOffsetY;
            _scrollBar.WakeOverlay();
            InvalidateVisual();
        }
    }

    public float MaxScrollOffsetY => _maxScrollOffsetY;

    public string DraftText
    {
        get => _draftText;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_draftText, next, StringComparison.Ordinal)) return;
            _draftText = next;
            _suppressDraftSync = true;
            try
            {
                _inputField.Text = _draftText;
            }
            finally
            {
                _suppressDraftSync = false;
            }
            InvalidateVisual();
        }
    }

    public string OutgoingSenderName
    {
        get => _outgoingSenderName;
        set => _outgoingSenderName = string.IsNullOrWhiteSpace(value) ? "Me" : value.Trim();
    }

    /// <summary>
    /// Appends <paramref name="message"/> to the conversation transcript.
    /// </summary>
    public MacChatView AddMessage(MacChatMessage message)
    {
        if (message == null)
            throw new ArgumentNullException(nameof(message));

        if (string.IsNullOrWhiteSpace(message.Id))
            message.Id = Guid.NewGuid().ToString("N");

        _messages.Add(message);
        if (!message.IsOutgoing)
            EnsureAvatarForMessage(message);
        _layoutDirty = true;
        EnsureLayoutComputed();
        InvalidateMeasure();
        InvalidateVisual();
        return this;
    }

    /// <summary>
    /// Sends the current non-empty <see cref="DraftText"/> as an outgoing message, clears the composer,
    /// scrolls to the bottom, and raises <see cref="MessageSent"/>.
    /// </summary>
    public MacChatMessage? SendDraft()
    {
        string trimmed = (_draftText ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            return null;

        var message = new MacChatMessage(
            Guid.NewGuid().ToString("N"),
            _outgoingSenderName,
            trimmed,
            DateTime.Now,
            isOutgoing: true,
            status: MacChatMessageStatus.Sent);

        _messages.Add(message);
        _layoutDirty = true;

        DraftText = string.Empty;
        ScrollToBottom();
        InvalidateMeasure();
        InvalidateVisual();

        MessageSent?.Invoke(trimmed);
        return message;
    }

    /// <summary>
    /// Removes all messages from the transcript and resets scroll position.
    /// </summary>
    public void ClearMessages()
    {
        foreach (MacAvatar avatar in _avatarsByMessage.Values)
        {
            RemoveChild(avatar);
        }

        _avatarsByMessage.Clear();
        _messages.Clear();
        _layoutItems.Clear();
        _scrollOffsetY = 0f;
        _maxScrollOffsetY = 0f;
        _contentExtentHeight = 0f;
        _hoveredMessageIndex = -1;
        _pressedMessageIndex = -1;
        _layoutDirty = false;
        UpdateScrollBarMetrics();
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>
    /// Scrolls the message feed to the latest message at the bottom of the transcript.
    /// </summary>
    public void ScrollToBottom()
    {
        EnsureLayoutComputed();
        _scrollOffsetY = _maxScrollOffsetY;
        _scrollBar.Offset = _scrollOffsetY;
        _scrollBar.WakeOverlay();
        InvalidateVisual();
    }

    private bool CanSendDraft => !string.IsNullOrWhiteSpace(_draftText);

    private void OnScrollBarOffsetChanged(float newOffset)
    {
        float clamped = MathHelper.Clamp(newOffset, 0f, _maxScrollOffsetY);
        if (MathHelper.Approximately(_scrollOffsetY, clamped))
            return;

        _scrollOffsetY = clamped;
        InvalidateVisual();
    }

    private MacTextStyle CreateBubbleTextStyle(MacTheme theme, MacColor color) =>
        theme.Typography.Body with
        {
            FontSize = 13.5f,
            LineHeight = 18.5f,
            Weight = MacFontWeight.Regular,
            Color = color,
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None,
            WordWrap = true
        };

    private void EnsureLayoutComputed()
    {
        float targetWidth = _viewportRect.Width > 1f
            ? _viewportRect.Width
            : Bounds.Width > 1f
                ? Bounds.Width - Padding.Horizontal
                : 460f;

        if (!_layoutDirty && MathHelper.Approximately(_lastLayoutWidth, targetWidth))
            return;

        bool wasSuppressed = _suppressChildLayoutInvalidation;
        _suppressChildLayoutInvalidation = true;
        try
        {
            RebuildMessageLayout(targetWidth);
        }
        finally
        {
            _suppressChildLayoutInvalidation = wasSuppressed;
        }
    }

    private void RebuildMessageLayout(float viewportWidth)
    {
        _layoutItems.Clear();
        _lastLayoutWidth = viewportWidth;
        _layoutDirty = false;

        if (_messages.Count == 0 || viewportWidth <= 10f)
        {
            _contentExtentHeight = 0f;
            UpdateScrollBarMetrics();
            return;
        }

        MacTheme theme = EffectiveTheme;
        MacTextStyle measureStyle = CreateBubbleTextStyle(theme, theme.LabelColor);

        float feedLeft = HorizontalFeedPadding;
        float feedRight = Math.Max(feedLeft + 60f, viewportWidth - HorizontalFeedPadding - 10f);
        float avatarReserve = _showAvatars ? AvatarSize + AvatarGap : 0f;
        float maxBubbleW = MathHelper.Clamp((feedRight - feedLeft - avatarReserve) * 0.72f, 110f, 440f);
        float maxTextW = Math.Max(40f, maxBubbleW - BubblePadX * 2f);

        int lastOutgoingIndex = -1;
        for (int i = _messages.Count - 1; i >= 0; i--)
        {
            if (_messages[i].IsOutgoing)
            {
                lastOutgoingIndex = i;
                break;
            }
        }

        float y = 14f;

        for (int i = 0; i < _messages.Count; i++)
        {
            MacChatMessage msg = _messages[i];
            MacChatMessage? prev = i > 0 ? _messages[i - 1] : null;
            MacChatMessage? next = i + 1 < _messages.Count ? _messages[i + 1] : null;

            bool showSeparator = _showTimestamps && ShouldShowTimestampSeparator(prev, msg);
            string? separatorText = showSeparator ? FormatTimestampSeparator(msg.Timestamp) : null;

            bool sameAsPrev = prev != null &&
                              !showSeparator &&
                              prev.IsOutgoing == msg.IsOutgoing &&
                              string.Equals(prev.SenderName, msg.SenderName, StringComparison.OrdinalIgnoreCase) &&
                              Math.Abs((msg.Timestamp - prev.Timestamp).TotalMinutes) < 3.0;

            bool nextShowsSeparator = next != null && _showTimestamps && ShouldShowTimestampSeparator(msg, next);
            bool sameAsNext = next != null &&
                              !nextShowsSeparator &&
                              next.IsOutgoing == msg.IsOutgoing &&
                              string.Equals(next.SenderName, msg.SenderName, StringComparison.OrdinalIgnoreCase) &&
                              Math.Abs((next.Timestamp - msg.Timestamp).TotalMinutes) < 3.0;

            bool hasTail = !sameAsNext;
            bool showSenderName = !msg.IsOutgoing && !sameAsPrev && !string.IsNullOrWhiteSpace(msg.SenderName);
            bool hasReaction = !string.IsNullOrWhiteSpace(msg.ReactionEmoji);
            bool showStatus = msg.IsOutgoing &&
                              (i == lastOutgoingIndex ||
                               msg.Status == MacChatMessageStatus.Failed ||
                               msg.Status == MacChatMessageStatus.Sending);

            if (i > 0)
            {
                y += showSeparator ? 14f : sameAsPrev ? 4f : 12f;
            }

            if (hasReaction && !showSeparator && !showSenderName)
            {
                y += 8f;
            }

            MacRect separatorRect = MacRect.Empty;
            if (showSeparator)
            {
                separatorRect = new MacRect(feedLeft, y, Math.Max(0f, feedRight - feedLeft), TimestampHeight);
                y += TimestampHeight + 6f;
            }

            MacSize measuredText = MacTextMetrics.Measure(msg.Content, measureStyle, maxTextW);
            float bubbleW = MathHelper.Clamp(measuredText.Width + BubblePadX * 2f + 2f, 44f, maxBubbleW);
            float bubbleH = Math.Max(34f, measuredText.Height + BubblePadY * 2f);

            float bubbleX = msg.IsOutgoing
                ? Math.Max(feedLeft, feedRight - bubbleW - 5f)
                : feedLeft + avatarReserve + 4f;

            MacRect senderRect = MacRect.Empty;
            if (showSenderName)
            {
                senderRect = new MacRect(bubbleX + 10f, y, Math.Max(40f, feedRight - bubbleX - 10f), SenderCaptionHeight);
                y += SenderCaptionHeight + 2f;
            }

            MacRect bubbleRect = new(bubbleX, y, bubbleW, bubbleH);
            MacRect textRect = new(
                bubbleRect.X + BubblePadX,
                bubbleRect.Y + BubblePadY * 0.5f,
                Math.Max(0f, bubbleRect.Width - BubblePadX * 2f),
                Math.Max(0f, bubbleRect.Height - BubblePadY));

            MacRect avatarRect = MacRect.Empty;
            if (!msg.IsOutgoing && _showAvatars && hasTail)
            {
                avatarRect = new MacRect(
                    feedLeft,
                    bubbleRect.Bottom - AvatarSize,
                    AvatarSize,
                    AvatarSize);

                MacAvatar avatar = EnsureAvatarForMessage(msg);
                avatar.DisplayName = msg.SenderName;
                avatar.BackgroundColor = msg.AvatarColor;
                avatar.Size = AvatarSize;
                avatar.IsCircular = true;
                avatar.IsVisible = true;
            }
            else if (_avatarsByMessage.TryGetValue(msg, out MacAvatar? hiddenAvatar))
            {
                hiddenAvatar.IsVisible = false;
            }

            y = bubbleRect.Bottom;

            MacRect statusRect = MacRect.Empty;
            string? statusLabel = null;
            if (showStatus)
            {
                statusLabel = FormatStatusLabel(msg.Status);
                statusRect = new MacRect(feedLeft, y + 2f, Math.Max(0f, bubbleRect.Right - feedLeft - 4f), StatusCaptionHeight);
                y += StatusCaptionHeight + 3f;
            }

            _layoutItems.Add(new MessageLayoutItem(
                Index: i,
                Message: msg,
                SeparatorRect: separatorRect,
                SeparatorText: separatorText,
                SenderRect: senderRect,
                BubbleRect: bubbleRect,
                TextRect: textRect,
                AvatarRect: avatarRect,
                StatusRect: statusRect,
                StatusLabel: statusLabel,
                HasTail: hasTail));
        }

        _contentExtentHeight = y + 16f;
        UpdateScrollBarMetrics();
    }

    private void UpdateScrollBarMetrics()
    {
        float viewportH = _viewportRect.Height;
        _maxScrollOffsetY = Math.Max(0f, _contentExtentHeight - viewportH);
        _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, _maxScrollOffsetY);

        _scrollBar.ViewportSize = viewportH;
        _scrollBar.ExtentSize = _contentExtentHeight;
        _scrollBar.Offset = _scrollOffsetY;
        _scrollBar.IsVisible = _scrollBar.CanScroll;
    }

    private int HitTestMessageBubble(MacPoint point)
    {
        if (!_viewportRect.Contains(point))
            return -1;

        EnsureLayoutComputed();
        float localX = point.X - _viewportRect.X;
        float localY = point.Y - _viewportRect.Y + _scrollOffsetY;

        for (int i = 0; i < _layoutItems.Count; i++)
        {
            if (_layoutItems[i].BubbleRect.Contains(localX, localY))
                return i;
        }

        return -1;
    }

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!IsVisible || !IsHitTestVisible || Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        if (_scrollBar.IsVisible && _scrollBar.CanScroll)
        {
            MacElement? barHit = _scrollBar.HitTest(localPoint);
            if (barHit != null) return barHit;
        }

        if (_showInputBar && _inputField.IsVisible)
        {
            MacElement? fieldHit = _inputField.HitTest(localPoint);
            if (fieldHit != null) return fieldHit;
        }

        return this;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        bool sendHover = _showInputBar && CanSendDraft && !_sendButtonRect.IsEmpty && _sendButtonRect.Contains(e.Position);
        int msgHover = sendHover ? -1 : HitTestMessageBubble(e.Position);

        Cursor = (sendHover || msgHover >= 0) ? MacCursorType.Hand : MacCursorType.Arrow;

        if (_isSendHovered != sendHover || _hoveredMessageIndex != msgHover)
        {
            _isSendHovered = sendHover;
            _hoveredMessageIndex = msgHover;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        if (_isSendHovered || _isSendPressed || _hoveredMessageIndex != -1 || _pressedMessageIndex != -1)
        {
            _isSendHovered = false;
            _isSendPressed = false;
            _hoveredMessageIndex = -1;
            _pressedMessageIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (_showInputBar && !_sendButtonRect.IsEmpty && _sendButtonRect.Contains(e.Position))
        {
            if (CanSendDraft)
            {
                _isSendPressed = true;
                e.Handled = true;
                InvalidateVisual();
            }
            return;
        }

        int hitIdx = HitTestMessageBubble(e.Position);
        if (hitIdx >= 0)
        {
            _pressedMessageIndex = hitIdx;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isSendPressed)
        {
            _isSendPressed = false;
            e.Handled = true;
            InvalidateVisual();
            if (CanSendDraft && _sendButtonRect.Contains(e.Position))
            {
                SendDraft();
            }
            return;
        }

        if (_pressedMessageIndex >= 0)
        {
            int pressed = _pressedMessageIndex;
            _pressedMessageIndex = -1;
            e.Handled = true;
            InvalidateVisual();

            if (HitTestMessageBubble(e.Position) == pressed && pressed < _layoutItems.Count)
            {
                MessageClicked?.Invoke(_layoutItems[pressed].Message);
            }
        }
    }

    public override void OnPointerCaptureLost()
    {
        if (_isSendPressed || _pressedMessageIndex != -1)
        {
            _isSendPressed = false;
            _pressedMessageIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || _maxScrollOffsetY <= 0.5f)
            return;

        if (!_viewportRect.Contains(e.Position))
            return;

        float step = 42f;
        float next = MathHelper.Clamp(_scrollOffsetY - e.DeltaY * step, 0f, _maxScrollOffsetY);
        if (!MathHelper.Approximately(_scrollOffsetY, next))
        {
            _scrollOffsetY = next;
            _scrollBar.Offset = _scrollOffsetY;
            _scrollBar.WakeOverlay();
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float w = float.IsInfinity(availableSize.Width) ? 520f : Math.Max(260f, availableSize.Width);
        float h = float.IsInfinity(availableSize.Height) ? 560f : Math.Max(200f, availableSize.Height);

        _scrollBar.Measure(new MacSize(10f, Math.Max(60f, h - (_showInputBar ? InputBarHeight : 0f))));
        if (_showInputBar)
        {
            _inputField.Measure(new MacSize(Math.Max(120f, w - 76f), 32f));
        }

        return new MacSize(w, h);
    }

    public override void InvalidateMeasure()
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateMeasure();
    }

    public override void InvalidateArrange()
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateArrange();
    }

    public override void InvalidateVisual(MacRect? dirtyBounds)
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateVisual(dirtyBounds);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        MacRect inner = bounds.Deflate(Padding);
        if (inner.IsEmpty)
            return;

        float barH = _showInputBar ? Math.Min(InputBarHeight, inner.Height) : 0f;
        _viewportRect = new MacRect(inner.X, inner.Y, inner.Width, Math.Max(0f, inner.Height - barH));
        _inputBarRect = _showInputBar
            ? new MacRect(inner.X, _viewportRect.Bottom, inner.Width, barH)
            : MacRect.Empty;

        _suppressChildLayoutInvalidation = true;
        try
        {
            _layoutDirty = true;
            RebuildMessageLayout(_viewportRect.Width);

            MacRect barRect = new(
                _viewportRect.Right - 11f,
                _viewportRect.Top + 4f,
                10f,
                Math.Max(0f, _viewportRect.Height - 8f));
            if (_scrollBar.IsVisible && _scrollBar.IsMeasureDirty)
                _scrollBar.Measure(barRect.Size);
            _scrollBar.Arrange(barRect);

            if (_showInputBar && !_inputBarRect.IsEmpty)
            {
                float padX = 14f;
                float sendY = _inputBarRect.CenterY - SendButtonSize * 0.5f;
                _sendButtonRect = new MacRect(_inputBarRect.Right - padX - SendButtonSize, sendY, SendButtonSize, SendButtonSize);

                float fieldH = 32f;
                float fieldW = Math.Max(60f, _sendButtonRect.Left - 8f - (_inputBarRect.X + padX));
                MacRect fieldRect = new(_inputBarRect.X + padX, _inputBarRect.CenterY - fieldH * 0.5f, fieldW, fieldH);
                _inputField.IsVisible = true;
                if (_inputField.IsMeasureDirty)
                    _inputField.Measure(fieldRect.Size);
                _inputField.Arrange(fieldRect);
            }
            else
            {
                _sendButtonRect = MacRect.Empty;
                _inputField.IsVisible = false;
                _inputField.Arrange(MacRect.Empty);
            }
        }
        finally
        {
            _suppressChildLayoutInvalidation = false;
        }
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float outerRadius = theme.IsLiquidGlass ? 16f : 12f;
        MacCornerRadius outerCorner = new(outerRadius);

        canvas.DrawShadow(Bounds, outerCorner, theme.CardShadow, squircle: true);

        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(Bounds, outerCorner, theme.CardGlass, squircle: true);
            canvas.DrawRoundRect(
                Bounds,
                outerCorner,
                fill: null,
                stroke: ApplyElementOpacity(theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.16) : theme.BorderLow),
                strokeWidth: 1f,
                squircle: true);
        }
        else
        {
            MacColor bg = theme.IsDark ? MacColor.FromHex("#1C1C1E") : MacColor.White;
            canvas.DrawRoundRect(
                Bounds,
                outerCorner,
                new MacSolidBrush(ApplyElementOpacity(bg)),
                stroke: ApplyElementOpacity(theme.BorderLow),
                strokeWidth: 1f,
                squircle: true);
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        float outerRadius = theme.IsLiquidGlass ? 16f : 12f;
        MacCornerRadius outerCorner = new(outerRadius);

        canvas.Save();
        try
        {
            canvas.ClipRoundRect(Bounds, outerCorner, squircle: true);

            RenderTranscriptFeed(canvas, theme);

            if (_scrollBar.IsVisible && _scrollBar.CanScroll)
            {
                _scrollBar.Render(canvas);
            }

            if (_showInputBar && !_inputBarRect.IsEmpty)
            {
                RenderInputBar(canvas, theme);
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void RenderTranscriptFeed(IMacCanvas canvas, MacTheme theme)
    {
        if (_viewportRect.IsEmpty)
            return;

        EnsureLayoutComputed();

        canvas.Save();
        try
        {
            canvas.ClipRect(_viewportRect);

            if (_layoutItems.Count == 0)
            {
                MacTextStyle emptyStyle = theme.Typography.Body with
                {
                    FontSize = 13f,
                    Color = ApplyElementOpacity(theme.TertiaryLabelColor),
                    Alignment = MacTextAlignment.Center,
                    VerticalAlignment = MacVerticalAlignment.Center
                };
                canvas.DrawText("No Messages", _viewportRect, emptyStyle);
                return;
            }

            for (int i = 0; i < _layoutItems.Count; i++)
            {
                MessageLayoutItem item = _layoutItems[i];
                float topY = _viewportRect.Y + item.BubbleRect.Y - _scrollOffsetY;
                float bottomY = _viewportRect.Y + (item.StatusRect.IsEmpty ? item.BubbleRect.Bottom : item.StatusRect.Bottom) - _scrollOffsetY;

                // Skip offscreen items cleanly
                if (bottomY < _viewportRect.Top - 36f || topY > _viewportRect.Bottom + 36f)
                    continue;

                float ox = _viewportRect.X;
                float oy = _viewportRect.Y - _scrollOffsetY;

                // Centered timestamp separator
                if (!item.SeparatorRect.IsEmpty && !string.IsNullOrEmpty(item.SeparatorText))
                {
                    MacRect sepRect = item.SeparatorRect.Offset(ox, oy);
                    MacTextStyle sepStyle = theme.Typography.Subheadline with
                    {
                        FontSize = 11f,
                        Weight = MacFontWeight.Medium,
                        Color = ApplyElementOpacity(theme.SecondaryLabelColor),
                        Alignment = MacTextAlignment.Center,
                        VerticalAlignment = MacVerticalAlignment.Center
                    };
                    canvas.DrawText(item.SeparatorText!, sepRect, sepStyle);
                }

                // Incoming group sender name caption
                if (!item.SenderRect.IsEmpty && !string.IsNullOrEmpty(item.Message.SenderName))
                {
                    MacRect senderRect = item.SenderRect.Offset(ox, oy);
                    MacTextStyle senderStyle = theme.Typography.Subheadline with
                    {
                        FontSize = 11f,
                        Weight = MacFontWeight.Medium,
                        Color = ApplyElementOpacity(theme.SecondaryLabelColor),
                        Alignment = MacTextAlignment.Start,
                        VerticalAlignment = MacVerticalAlignment.Center,
                        Trimming = MacTextTrimming.CharacterEllipsis
                    };
                    canvas.DrawText(item.Message.SenderName, senderRect, senderStyle);
                }

                // Incoming MacAvatar aligned to bottom of bubble
                if (!item.AvatarRect.IsEmpty && _avatarsByMessage.TryGetValue(item.Message, out MacAvatar? avatar))
                {
                    MacRect avatarRect = item.AvatarRect.Offset(ox, oy);
                    _suppressChildLayoutInvalidation = true;
                    try
                    {
                        if (avatar.IsVisible && avatar.IsMeasureDirty)
                            avatar.Measure(avatarRect.Size);
                        avatar.Arrange(avatarRect);
                    }
                    finally
                    {
                        _suppressChildLayoutInvalidation = false;
                    }
                    avatar.Render(canvas);
                }

                // Message bubble with iMessage gradient, curved tail, and crisp typography
                MacRect bubbleRect = item.BubbleRect.Offset(ox, oy);
                bool hovered = i == _hoveredMessageIndex;
                bool pressed = i == _pressedMessageIndex;
                DrawMessageBubble(canvas, theme, item.Message, bubbleRect, item.HasTail, hovered, pressed);

                MacColor textColor = item.Message.IsOutgoing ? MacColor.White : theme.LabelColor;
                MacTextStyle textStyle = CreateBubbleTextStyle(theme, ApplyElementOpacity(textColor));
                canvas.DrawText(item.Message.Content, item.TextRect.Offset(ox, oy), textStyle);

                // Optional Apple iMessage Tapback reaction pill
                if (!string.IsNullOrWhiteSpace(item.Message.ReactionEmoji))
                {
                    DrawTapbackBadge(canvas, theme, bubbleRect, item.Message.IsOutgoing, item.Message.ReactionEmoji!);
                }

                // Delivery / Read status caption
                if (!item.StatusRect.IsEmpty && !string.IsNullOrEmpty(item.StatusLabel))
                {
                    MacColor statusColor = item.Message.Status == MacChatMessageStatus.Failed
                        ? theme.DestructiveColor
                        : theme.SecondaryLabelColor;
                    MacTextStyle statusStyle = theme.Typography.Caption1 with
                    {
                        FontSize = 10.5f,
                        Weight = item.Message.Status == MacChatMessageStatus.Failed ? MacFontWeight.SemiBold : MacFontWeight.Medium,
                        Color = ApplyElementOpacity(statusColor),
                        Alignment = MacTextAlignment.End,
                        VerticalAlignment = MacVerticalAlignment.Center
                    };
                    canvas.DrawText(item.StatusLabel!, item.StatusRect.Offset(ox, oy), statusStyle);
                }
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private MacAvatar EnsureAvatarForMessage(MacChatMessage message)
    {
        if (_avatarsByMessage.TryGetValue(message, out MacAvatar? existing))
            return existing;

        var avatar = new MacAvatar(message.SenderName, AvatarSize)
        {
            BackgroundColor = message.AvatarColor,
            IsCircular = true,
            IsHitTestVisible = false,
            IsVisible = !message.IsOutgoing && _showAvatars
        };
        _avatarsByMessage[message] = avatar;
        AddChild(avatar);
        return avatar;
    }

    private void DrawMessageBubble(
        IMacCanvas canvas,
        MacTheme theme,
        MacChatMessage message,
        MacRect rect,
        bool hasTail,
        bool isHovered,
        bool isPressed)
    {
        MacBrush fill;
        MacColor? stroke = null;
        float strokeWidth = 0.75f;

        if (message.IsOutgoing)
        {
            MacColor top = isPressed
                ? theme.AccentDark
                : isHovered
                    ? theme.AccentLight.Lighten(4)
                    : theme.AccentLight;
            MacColor bottom = isPressed
                ? theme.AccentDark2
                : isHovered
                    ? theme.AccentColor.Lighten(3)
                    : theme.AccentColor;
            fill = MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom));
            stroke = ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.14 : 0.22));
        }
        else
        {
            if (theme.IsDark)
            {
                MacColor top = isPressed ? MacColor.FromHex("#242426") : isHovered ? MacColor.FromHex("#363639") : MacColor.FromHex("#303033");
                MacColor bottom = isPressed ? MacColor.FromHex("#1F1F21") : MacColor.FromHex("#29292C");
                fill = MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom));
                stroke = ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsLiquidGlass ? 0.14 : 0.08));
            }
            else
            {
                MacColor top = isPressed ? MacColor.FromHex("#DCDCE0") : isHovered ? MacColor.FromHex("#F0F0F3") : MacColor.FromHex("#ECECEF");
                MacColor bottom = isPressed ? MacColor.FromHex("#D6D6DA") : MacColor.FromHex("#E4E4E9");
                fill = MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom));
                stroke = theme.IsLiquidGlass
                    ? ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.80))
                    : ApplyElementOpacity(MacColor.FromRgba(0, 0, 0, 0.04));
            }
        }

        float radius = Math.Min(BubbleCornerRadius, Math.Min(rect.Width * 0.45f, rect.Height * 0.48f));
        MacCornerRadius corner = new(radius);

        // Soft ambient drop shadow
        MacBoxShadow bubbleShadow = new(
            0f,
            1f,
            3.5f,
            0f,
            MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.28 : 0.06));
        canvas.DrawShadow(rect, corner, bubbleShadow, squircle: false);

        if (hasTail)
        {
            MacVectorPath bubblePath = BuildBubbleWithTailPath(rect, radius, message.IsOutgoing);
            canvas.DrawPath(bubblePath, fill, stroke, strokeWidth, roundCap: true);
        }
        else
        {
            canvas.DrawRoundRect(rect, corner, fill, stroke, strokeWidth, squircle: false);
        }

        // Subtle overhead specular highlight on outgoing iMessage bubble
        if (message.IsOutgoing && rect.Width > radius * 2f + 4f)
        {
            canvas.DrawLine(
                new MacPoint(rect.Left + radius, rect.Top + 1f),
                new MacPoint(rect.Right - radius, rect.Top + 1f),
                ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.24)),
                0.85f,
                roundCap: true);
        }
    }

    private static MacVectorPath BuildBubbleWithTailPath(MacRect rect, float r, bool isOutgoing)
    {
        const float kappa = 0.55228475f;
        float k = r * kappa;
        float x = rect.X;
        float y = rect.Y;
        float w = rect.Width;
        float h = rect.Height;
        float tail = 5.5f;
        float tailStart = Math.Min(12f, r);
        float pinch = Math.Min(10f, r * 0.65f);

        var path = new MacVectorPath();

        if (isOutgoing)
        {
            path.MoveTo(x + r, y);
            path.LineTo(x + w - r, y);
            path.CubicTo(x + w - r + k, y, x + w, y + r - k, x + w, y + r);
            path.LineTo(x + w, y + h - tailStart);
            // Organic bottom-right iMessage tail curl
            path.CubicTo(x + w, y + h - 3.2f, x + w + tail * 0.55f, y + h - 0.6f, x + w + tail, y + h);
            path.CubicTo(x + w + tail * 0.15f, y + h + 0.5f, x + w - 3.2f, y + h - 0.7f, x + w - pinch, y + h - 2.0f);
            path.QuadTo(x + w - r * 0.85f, y + h, x + w - r, y + h);
            path.LineTo(x + r, y + h);
            path.CubicTo(x + r - k, y + h, x, y + h - r + k, x, y + h - r);
            path.LineTo(x, y + r);
            path.CubicTo(x, y + r - k, x + r - k, y, x + r, y);
            path.Close();
        }
        else
        {
            path.MoveTo(x + r, y);
            path.LineTo(x + w - r, y);
            path.CubicTo(x + w - r + k, y, x + w, y + r - k, x + w, y + r);
            path.LineTo(x + w, y + h - r);
            path.CubicTo(x + w, y + h - r + k, x + w - r + k, y + h, x + w - r, y + h);
            path.LineTo(x + r, y + h);
            // Organic bottom-left iMessage tail curl
            path.QuadTo(x + r * 0.85f, y + h, x + pinch, y + h - 2.0f);
            path.CubicTo(x + 3.2f, y + h - 0.7f, x - tail * 0.15f, y + h + 0.5f, x - tail, y + h);
            path.CubicTo(x - tail * 0.55f, y + h - 0.6f, x, y + h - 3.2f, x, y + h - tailStart);
            path.LineTo(x, y + r);
            path.CubicTo(x, y + r - k, x + r - k, y, x + r, y);
            path.Close();
        }

        return path;
    }

    private void DrawTapbackBadge(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect bubbleRect,
        bool isOutgoing,
        string reaction)
    {
        float badgeH = 22f;
        MacTextStyle emojiStyle = theme.Typography.Body with
        {
            FontSize = 11.5f,
            Weight = MacFontWeight.Medium,
            Color = ApplyElementOpacity(theme.LabelColor),
            Alignment = MacTextAlignment.Center,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.None
        };

        float textW = MacTextMetrics.MeasureSingleLineWidth(reaction, emojiStyle);
        float badgeW = Math.Max(24f, textW + 12f);
        float bx = isOutgoing ? bubbleRect.Left - 6f : bubbleRect.Right - badgeW + 6f;
        float by = bubbleRect.Top - 10f;
        MacRect badgeRect = new(bx, by, badgeW, badgeH);
        MacCornerRadius pillCorner = new(badgeH * 0.5f);

        MacColor fill = theme.IsDark ? MacColor.FromHex("#3A3A3E") : MacColor.White;
        MacColor stroke = theme.IsDark
            ? MacColor.FromRgba(255, 255, 255, 0.18)
            : MacColor.FromRgba(0, 0, 0, 0.10);

        canvas.DrawShadow(badgeRect, pillCorner, theme.ButtonShadow, squircle: false);
        canvas.DrawRoundRect(
            badgeRect,
            pillCorner,
            new MacSolidBrush(ApplyElementOpacity(fill)),
            stroke: ApplyElementOpacity(stroke),
            strokeWidth: 0.85f,
            squircle: false);

        // Signature tiny Tapback connector bubble dot
        float dotSize = 5f;
        float dotX = isOutgoing ? badgeRect.Right - 6f : badgeRect.Left + 1f;
        float dotY = badgeRect.Bottom - 2.5f;
        canvas.DrawEllipse(
            new MacRect(dotX, dotY, dotSize, dotSize),
            new MacSolidBrush(ApplyElementOpacity(fill)),
            stroke: ApplyElementOpacity(stroke),
            strokeWidth: 0.65f);

        canvas.DrawText(reaction, badgeRect, emojiStyle);
    }

    private void RenderInputBar(IMacCanvas canvas, MacTheme theme)
    {
        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(_inputBarRect, MacCornerRadius.Zero, theme.SidebarGlass, squircle: false);
        }
        else
        {
            MacColor barBg = theme.IsDark
                ? MacColor.FromRgba(34, 34, 36, 0.94)
                : MacColor.FromRgba(246, 246, 248, 0.96);
            canvas.DrawRect(_inputBarRect, new MacSolidBrush(ApplyElementOpacity(barBg)));
        }

        // Top hairline divider above input bar
        canvas.DrawLine(
            new MacPoint(_inputBarRect.Left, _inputBarRect.Top + 0.5f),
            new MacPoint(_inputBarRect.Right, _inputBarRect.Top + 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        // Pill MacTextField
        _inputField.Render(canvas);

        // Iconic circular accent Up-Arrow send button
        if (!_sendButtonRect.IsEmpty)
        {
            bool active = CanSendDraft && IsEnabled;
            MacCornerRadius circle = new(_sendButtonRect.Width * 0.5f);

            if (active)
            {
                MacColor top = _isSendPressed
                    ? theme.AccentDark
                    : _isSendHovered
                        ? theme.AccentLight.Lighten(5)
                        : theme.AccentLight;
                MacColor bottom = _isSendPressed
                    ? theme.AccentDark2
                    : _isSendHovered
                        ? theme.AccentColor.Lighten(4)
                        : theme.AccentColor;

                if (!_isSendPressed)
                    canvas.DrawShadow(_sendButtonRect, circle, theme.ButtonShadow, squircle: false);

                canvas.DrawEllipse(
                    _sendButtonRect,
                    MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
                    stroke: ApplyElementOpacity(theme.AccentDark2.WithOpacity(0.45)),
                    strokeWidth: 0.75f);
            }
            else
            {
                MacColor mutedBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.12)
                    : MacColor.FromRgba(0, 0, 0, 0.10);
                canvas.DrawEllipse(
                    _sendButtonRect,
                    new MacSolidBrush(ApplyElementOpacity(mutedBg)));
            }

            // Crisp SF-style Up-Arrow vector glyph inside the send button
            MacColor arrowColor = active
                ? MacColor.White
                : theme.TertiaryLabelColor;
            DrawUpArrowGlyph(canvas, _sendButtonRect, ApplyElementOpacity(arrowColor));
        }
    }

    private static void DrawUpArrowGlyph(IMacCanvas canvas, MacRect circleRect, MacColor color)
    {
        float cx = circleRect.CenterX;
        float cy = circleRect.CenterY;
        float halfH = 5.6f;
        float wing = 4.2f;

        var arrow = new MacVectorPath();
        // Vertical shaft
        arrow.MoveTo(cx, cy + halfH);
        arrow.LineTo(cx, cy - halfH + 0.4f);
        // Arrow head chevron
        arrow.MoveTo(cx - wing, cy - 0.8f);
        arrow.LineTo(cx, cy - halfH);
        arrow.LineTo(cx + wing, cy - 0.8f);

        canvas.DrawPath(arrow, fill: null, stroke: color, strokeWidth: 2.0f, roundCap: true);
    }

    private static bool ShouldShowTimestampSeparator(MacChatMessage? prev, MacChatMessage current)
    {
        if (prev == null)
            return true;

        if (prev.Timestamp.Date != current.Timestamp.Date)
            return true;

        return Math.Abs((current.Timestamp - prev.Timestamp).TotalMinutes) >= 15.0;
    }

    private static string FormatTimestampSeparator(DateTime timestamp)
    {
        DateTime today = DateTime.Today;
        string timePart = timestamp.ToString("h:mm tt", CultureInfo.InvariantCulture);
        if (timestamp.Date == today)
            return "Today " + timePart;
        if (timestamp.Date == today.AddDays(-1))
            return "Yesterday " + timePart;

        return timestamp.ToString("ddd, MMM d, h:mm tt", CultureInfo.InvariantCulture);
    }

    private static string FormatStatusLabel(MacChatMessageStatus status) =>
        status switch
        {
            MacChatMessageStatus.Sending => "Sending\u2026",
            MacChatMessageStatus.Sent => "Sent",
            MacChatMessageStatus.Delivered => "Delivered",
            MacChatMessageStatus.Read => "Read",
            MacChatMessageStatus.Failed => "Not Delivered",
            _ => string.Empty
        };

    private sealed class MacChatInputField : MacTextField
    {
        public MacChatInputField(string placeholder)
            : base(placeholder)
        {
        }

        protected override float ResolveCornerRadius(MacTheme theme) => Bounds.Height * 0.5f;
    }

    private readonly record struct MessageLayoutItem(
        int Index,
        MacChatMessage Message,
        MacRect SeparatorRect,
        string? SeparatorText,
        MacRect SenderRect,
        MacRect BubbleRect,
        MacRect TextRect,
        MacRect AvatarRect,
        MacRect StatusRect,
        string? StatusLabel,
        bool HasTail);

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.List;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return "Chat View";
    }

    public override string? GetAccessibilityValue() =>
        _messages.Count == 1
            ? "1 message"
            : string.Format(CultureInfo.InvariantCulture, "{0} messages", _messages.Count);
}
