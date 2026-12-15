using System.Globalization;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Represents the lifecycle state of a <see cref="MacWebView"/> navigation operation.
/// </summary>
public enum MacWebViewNavigationState
{
    /// <summary>No navigation is active or navigation has been stopped.</summary>
    Idle = 0,

    /// <summary>A navigation request is currently in progress.</summary>
    Navigating = 1,

    /// <summary>The most recent navigation completed successfully.</summary>
    Completed = 2,

    /// <summary>The most recent navigation failed.</summary>
    Failed = 3
}

/// <summary>
/// Cancellable event payload raised right before a <see cref="MacWebView"/> starts navigating
/// to a URI or inline HTML document.
/// </summary>
public sealed class MacWebViewNavigationStartingEventArgs
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacWebViewNavigationStartingEventArgs"/>.
    /// </summary>
    /// <param name="uri">Target URI, or <see langword="null"/> when loading inline HTML without a base URI.</param>
    /// <param name="isHtmlString"><see langword="true"/> when navigating via inline HTML content.</param>
    public MacWebViewNavigationStartingEventArgs(Uri? uri, bool isHtmlString = false)
    {
        Uri = uri;
        IsHtmlString = isHtmlString;
    }

    /// <summary>
    /// Gets the destination URI for the navigation, if available.
    /// </summary>
    public Uri? Uri { get; }

    /// <summary>
    /// Gets a value indicating whether the navigation originates from an inline HTML string.
    /// </summary>
    public bool IsHtmlString { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the navigation should be cancelled.
    /// </summary>
    public bool Cancel { get; set; }
}

/// <summary>
/// Event payload raised after a <see cref="MacWebView"/> finishes navigating to a URI or inline HTML document.
/// </summary>
public sealed class MacWebViewNavigationCompletedEventArgs
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacWebViewNavigationCompletedEventArgs"/>.
    /// </summary>
    /// <param name="uri">Final resolved URI, if available.</param>
    /// <param name="isSuccess"><see langword="true"/> if navigation succeeded.</param>
    /// <param name="httpStatusCode">HTTP status code (or <c>200</c> for local/inline documents).</param>
    /// <param name="errorMessage">Optional diagnostic error message when <paramref name="isSuccess"/> is <see langword="false"/>.</param>
    public MacWebViewNavigationCompletedEventArgs(
        Uri? uri,
        bool isSuccess = true,
        int httpStatusCode = 200,
        string? errorMessage = null)
    {
        Uri = uri;
        IsSuccess = isSuccess;
        HttpStatusCode = httpStatusCode;
        ErrorMessage = errorMessage;
    }

    /// <summary>
    /// Gets the final URI of the completed navigation, if available.
    /// </summary>
    public Uri? Uri { get; }

    /// <summary>
    /// Gets a value indicating whether the navigation completed successfully.
    /// </summary>
    public bool IsSuccess { get; }

    /// <summary>
    /// Gets the HTTP status code reported for the navigation.
    /// </summary>
    public int HttpStatusCode { get; }

    /// <summary>
    /// Gets the optional error description when <see cref="IsSuccess"/> is <see langword="false"/>.
    /// </summary>
    public string? ErrorMessage { get; }
}

/// <summary>
/// Event payload raised when web content posts a string message to the host <see cref="MacWebView"/>.
/// </summary>
public sealed class MacWebViewWebMessageReceivedEventArgs
{
    /// <summary>
    /// Initializes a new instance of <see cref="MacWebViewWebMessageReceivedEventArgs"/>.
    /// </summary>
    /// <param name="message">UTF-16 string payload posted from the web view.</param>
    /// <param name="source">Originating document URI, if known.</param>
    public MacWebViewWebMessageReceivedEventArgs(string message, Uri? source = null)
    {
        Message = message ?? string.Empty;
        Source = source;
    }

    /// <summary>
    /// Gets the string message received from web content.
    /// </summary>
    public string Message { get; }

    /// <summary>
    /// Gets the originating document URI, if available.
    /// </summary>
    public Uri? Source { get; }
}

/// <summary>
/// Pluggable native browser engine adapter contract (for example Windows WebView2 or Linux WebKitGTK/CEF)
/// consumed by <see cref="MacWebView"/> without reflection or hard third-party package dependencies.
/// </summary>
public interface IMacWebViewAdapter : IDisposable
{
    /// <summary>
    /// Gets the native OS child window handle (<c>HWND</c> on Windows, <c>Window</c> on X11)
    /// to embed inside <see cref="MacNativeControlHost"/>, or <see cref="IntPtr.Zero"/> when not yet created.
    /// </summary>
    IntPtr NativeHandle { get; }

    /// <summary>Navigates the underlying browser engine to <paramref name="uri"/>.</summary>
    void Navigate(Uri uri);

    /// <summary>Loads inline HTML markup into the underlying browser engine.</summary>
    void NavigateToString(string html);

    /// <summary>Navigates backward one entry in the browser history.</summary>
    void GoBack();

    /// <summary>Navigates forward one entry in the browser history.</summary>
    void GoForward();

    /// <summary>Reloads the current page.</summary>
    void Reload();

    /// <summary>Stops any in-progress navigation.</summary>
    void Stop();

    /// <summary>Applies the requested page zoom factor (<c>0.25..5.0</c>).</summary>
    void SetZoomFactor(double zoomFactor);

    /// <summary>Evaluates JavaScript asynchronously inside the active document and returns its JSON-encoded result.</summary>
    Task<string?> ExecuteScriptAsync(string script, CancellationToken cancellationToken = default);

    /// <summary>Posts a string message from the host application into the web document.</summary>
    void PostWebMessageAsString(string message);

    /// <summary>Raised before the adapter starts navigating.</summary>
    event Action<MacWebViewNavigationStartingEventArgs>? NavigationStarting;

    /// <summary>Raised when the adapter finishes navigating.</summary>
    event Action<MacWebViewNavigationCompletedEventArgs>? NavigationCompleted;

    /// <summary>Raised when the active document title changes.</summary>
    event Action<string>? DocumentTitleChanged;

    /// <summary>Raised when web content posts a string message back to the host.</summary>
    event Action<MacWebViewWebMessageReceivedEventArgs>? WebMessageReceived;
}

/// <summary>
/// Cross-platform macOS Safari-inspired embedded web view control built on top of <see cref="MacNativeControlHost"/>.
/// Supports attaching any <see cref="IMacWebViewAdapter"/> (e.g. WebView2 on Windows or WebKitGTK/CEF on Linux),
/// optional Safari-style top address chrome with Back/Forward/Reload controls and automatic native viewport offsetting,
/// complete navigation history management, deterministic offline/headless preview rendering, script evaluation,
/// and bidirectional web messaging.
/// </summary>
public class MacWebView : MacNativeControlHost, IDisposable
{
    /// <summary>Minimum supported page zoom factor (<c>25%</c>).</summary>
    public const double MinZoomFactor = 0.25d;

    /// <summary>Maximum supported page zoom factor (<c>500%</c>).</summary>
    public const double MaxZoomFactor = 5.0d;

    /// <summary>Logical height (in DIP) of the optional Safari-style top address chrome bar.</summary>
    public const float AddressChromeHeight = 36f;

    private const int MaxHistoryEntries = 128;

    private enum ChromeButtonKind
    {
        None = 0,
        Back = 1,
        Forward = 2,
        Reload = 3
    }

    private readonly struct HistoryEntry
    {
        public HistoryEntry(Uri? uri, string? htmlContent, string title)
        {
            Uri = uri;
            HtmlContent = htmlContent;
            Title = title;
        }

        public Uri? Uri { get; }
        public string? HtmlContent { get; }
        public string Title { get; }
        public bool IsHtmlString => HtmlContent != null;

        public HistoryEntry WithUri(Uri? uri) => new(uri, HtmlContent, Title);
        public HistoryEntry WithTitle(string title) => new(Uri, HtmlContent, title);
    }

    private readonly struct ChromeLayout
    {
        public ChromeLayout(
            MacRect chromeRect,
            MacRect backRect,
            MacRect forwardRect,
            MacRect reloadRect,
            MacRect urlPillRect,
            MacRect viewportRect)
        {
            ChromeRect = chromeRect;
            BackRect = backRect;
            ForwardRect = forwardRect;
            ReloadRect = reloadRect;
            UrlPillRect = urlPillRect;
            ViewportRect = viewportRect;
        }

        public MacRect ChromeRect { get; }
        public MacRect BackRect { get; }
        public MacRect ForwardRect { get; }
        public MacRect ReloadRect { get; }
        public MacRect UrlPillRect { get; }
        public MacRect ViewportRect { get; }
    }

    private readonly List<HistoryEntry> _history = new();
    private int _historyIndex = -1;

    private Uri? _source;
    private string? _htmlContent;
    private string _cachedPlainTextPreview = string.Empty;
    private string _documentTitle = string.Empty;
    private MacWebViewNavigationState _navigationState = MacWebViewNavigationState.Idle;
    private double _zoomFactor = 1.0d;
    private bool _showAddressChrome;

    private IMacWebViewAdapter? _adapter;
    private bool _isAdapterSubscribed;
    private bool _suppressAdapterNavigationStarting;
    private bool _hasPendingProgrammaticNavigation;
    private bool _isWebViewDisposed;

    private MacThickness _userPadding = MacThickness.Zero;
    private MacThickness _lastAppliedBasePadding = MacThickness.Zero;

    private ChromeButtonKind _hoveredChromeButton = ChromeButtonKind.None;
    private ChromeButtonKind _pressedChromeButton = ChromeButtonKind.None;

    /// <summary>
    /// Raised right before a navigation begins. Set <see cref="MacWebViewNavigationStartingEventArgs.Cancel"/>
    /// to <see langword="true"/> to prevent navigation.
    /// </summary>
    public event Action<MacWebViewNavigationStartingEventArgs>? NavigationStarting;

    /// <summary>
    /// Raised after a navigation completes (successfully or with an error).
    /// </summary>
    public event Action<MacWebViewNavigationCompletedEventArgs>? NavigationCompleted;

    /// <summary>
    /// Raised whenever <see cref="Source"/> changes.
    /// </summary>
    public event Action<Uri?>? SourceChanged;

    /// <summary>
    /// Raised whenever <see cref="DocumentTitle"/> changes.
    /// </summary>
    public event Action<string>? DocumentTitleChanged;

    /// <summary>
    /// Raised whenever a string web message is received from the web view (or looped back in headless mode).
    /// </summary>
    public event Action<MacWebViewWebMessageReceivedEventArgs>? WebMessageReceived;

    /// <summary>
    /// Initializes a new instance of <see cref="MacWebView"/>, optionally binding an <see cref="IMacWebViewAdapter"/>.
    /// </summary>
    /// <param name="adapter">Optional native browser engine adapter to attach immediately.</param>
    public MacWebView(IMacWebViewAdapter? adapter = null)
        : base(IntPtr.Zero, placeholderText: "WebView")
    {
        if (adapter != null)
        {
            Adapter = adapter;
        }
    }

    /// <summary>
    /// Gets or sets the current document URI. Assigning a non-null URI triggers <see cref="Navigate(Uri)"/>;
    /// assigning <see langword="null"/> clears the current source and returns the control to <see cref="MacWebViewNavigationState.Idle"/>.
    /// </summary>
    public Uri? Source
    {
        get => _source;
        set
        {
            if (_isWebViewDisposed)
                return;

            if (value == null)
            {
                bool changed = _source != null || _htmlContent != null || _navigationState != MacWebViewNavigationState.Idle;
                Uri? previous = _source;
                _source = null;
                _htmlContent = null;
                _cachedPlainTextPreview = string.Empty;
                _navigationState = MacWebViewNavigationState.Idle;
                SetDocumentTitle(string.Empty);
                if (previous != null)
                    SourceChanged?.Invoke(null);
                if (changed)
                    InvalidateVisual();
                return;
            }

            Navigate(value);
        }
    }

    /// <summary>
    /// Gets the most recently loaded inline HTML markup, or <see langword="null"/> when displaying a URI.
    /// </summary>
    public string? HtmlContent => _htmlContent;

    /// <summary>
    /// Gets the current document title extracted from HTML markup, reported by <see cref="Adapter"/>,
    /// or derived from <see cref="Source"/>.
    /// </summary>
    public string DocumentTitle => _documentTitle;

    /// <summary>
    /// Gets the current navigation lifecycle state.
    /// </summary>
    public MacWebViewNavigationState NavigationState => _navigationState;

    /// <summary>
    /// Gets a value indicating whether at least one previous entry exists in the navigation history stack.
    /// </summary>
    public bool CanGoBack => _historyIndex > 0;

    /// <summary>
    /// Gets a value indicating whether at least one forward entry exists in the navigation history stack.
    /// </summary>
    public bool CanGoForward => _historyIndex >= 0 && _historyIndex < _history.Count - 1;

    /// <summary>
    /// Gets a value indicating whether a navigation is currently in progress.
    /// </summary>
    public bool IsLoading => _navigationState == MacWebViewNavigationState.Navigating;

    /// <summary>
    /// Gets or sets the page zoom factor, clamped to <c>[0.25 .. 5.0]</c> (default <c>1.0</c>).
    /// </summary>
    public double ZoomFactor
    {
        get => _zoomFactor;
        set
        {
            if (double.IsNaN(value))
                return;

            double clamped = double.IsPositiveInfinity(value)
                ? MaxZoomFactor
                : double.IsNegativeInfinity(value)
                    ? MinZoomFactor
                    : MathHelper.Clamp(value, MinZoomFactor, MaxZoomFactor);

            if (MathHelper.Approximately(_zoomFactor, clamped))
                return;

            _zoomFactor = clamped;
            if (!_isWebViewDisposed)
                _adapter?.SetZoomFactor(_zoomFactor);
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether to display a compact macOS Safari-style top bar
    /// containing Back, Forward, Reload/Stop buttons and a URL pill, automatically offsetting
    /// the embedded native child handle bounds beneath the chrome bar.
    /// </summary>
    public bool ShowAddressChrome
    {
        get => _showAddressChrome;
        set
        {
            if (_showAddressChrome == value)
                return;

            EnsureChromePaddingSynced();
            _showAddressChrome = value;
            if (!_showAddressChrome)
            {
                _hoveredChromeButton = ChromeButtonKind.None;
                _pressedChromeButton = ChromeButtonKind.None;
                Cursor = MacCursorType.Arrow;
            }

            ApplyEffectivePadding(syncNativeHost: true);
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets the outer padding around the web view frame (excluding the internal top offset reserved
    /// for <see cref="ShowAddressChrome"/>).
    /// </summary>
    public new MacThickness Padding
    {
        get
        {
            EnsureChromePaddingSynced();
            return _userPadding;
        }
        set
        {
            _userPadding = value;
            ApplyEffectivePadding(syncNativeHost: true);
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets or sets the native browser engine adapter backing this web view.
    /// Assigning an adapter subscribes to its lifecycle events and automatically calls
    /// <see cref="MacNativeControlHost.Attach(IntPtr)"/> when <see cref="IMacWebViewAdapter.NativeHandle"/> is non-zero.
    /// Swapping, clearing, detaching, or disposing cleanly unsubscribes and detaches any prior handle.
    /// </summary>
    public IMacWebViewAdapter? Adapter
    {
        get => _adapter;
        set
        {
            if (ReferenceEquals(_adapter, value))
                return;

            IMacWebViewAdapter? previous = _adapter;
            if (previous != null)
            {
                UnsubscribeAdapter(previous);
                _adapter = null;
                _hasPendingProgrammaticNavigation = false;
                Detach();
                ChildHandle = IntPtr.Zero;
            }

            if (_isWebViewDisposed || value == null)
            {
                InvalidateVisual();
                return;
            }

            _adapter = value;
            SubscribeAdapter(value);

            IntPtr nativeHandle = value.NativeHandle;
            if (nativeHandle != IntPtr.Zero)
            {
                EnsureChromePaddingSynced();
                Attach(nativeHandle);
            }

            if (!MathHelper.Approximately(_zoomFactor, 1.0d))
            {
                value.SetZoomFactor(_zoomFactor);
            }

            InvalidateVisual();
        }
    }

    /// <summary>
    /// Parses and normalizes <paramref name="url"/> (promoting bare hostnames such as <c>"example.com"</c>
    /// to <c>"https://example.com"</c>, or accepting absolute <c>http</c>, <c>https</c>, <c>file</c>,
    /// <c>about</c>, and <c>data</c> URIs) and navigates to the resulting URI.
    /// </summary>
    /// <param name="url">URL or bare host string to navigate to.</param>
    /// <returns><see langword="true"/> if navigation started or completed; <see langword="false"/> if the URL is invalid or cancelled.</returns>
    public bool Navigate(string url)
    {
        if (_isWebViewDisposed)
            return false;

        if (!TryNormalizeUri(url, out Uri? normalized) || normalized == null)
            return false;

        return Navigate(normalized);
    }

    /// <summary>
    /// Navigates to the specified absolute <paramref name="uri"/> (<c>http</c>, <c>https</c>, <c>file</c>,
    /// <c>about</c>, or <c>data</c> scheme).
    /// </summary>
    /// <param name="uri">Absolute URI to navigate to.</param>
    /// <returns><see langword="true"/> if navigation started or completed; <see langword="false"/> if invalid or cancelled.</returns>
    public bool Navigate(Uri uri)
    {
        if (_isWebViewDisposed || uri == null || !uri.IsAbsoluteUri || !IsSupportedScheme(uri.Scheme))
            return false;

        var startingArgs = new MacWebViewNavigationStartingEventArgs(uri, isHtmlString: false);
        NavigationStarting?.Invoke(startingArgs);
        if (startingArgs.Cancel)
            return false;

        Uri? previousSource = _source;
        _source = uri;
        _htmlContent = null;
        _cachedPlainTextPreview = string.Empty;
        _navigationState = MacWebViewNavigationState.Navigating;

        string derivedTitle = DeriveTitleFromUri(uri);
        PushHistoryEntry(new HistoryEntry(uri, htmlContent: null, derivedTitle));

        if (!UriEquals(previousSource, _source))
            SourceChanged?.Invoke(_source);

        if (_adapter != null)
        {
            _hasPendingProgrammaticNavigation = true;
            _suppressAdapterNavigationStarting = true;
            try
            {
                _adapter.Navigate(uri);
            }
            finally
            {
                _suppressAdapterNavigationStarting = false;
            }

            InvalidateVisual();
            return true;
        }

        // Headless / offline deterministic completion
        string resolvedTitle = derivedTitle;
        if (string.Equals(uri.Scheme, "data", StringComparison.OrdinalIgnoreCase))
        {
            string? dataHtml = TryExtractHtmlFromDataUri(uri);
            if (dataHtml != null)
            {
                string extractedDataTitle = ExtractHtmlTitle(dataHtml);
                if (extractedDataTitle.Length > 0)
                    resolvedTitle = extractedDataTitle;
                _cachedPlainTextPreview = ExtractPlainTextPreview(dataHtml);
            }
        }

        UpdateCurrentHistoryTitle(resolvedTitle);
        SetDocumentTitle(resolvedTitle);
        _navigationState = MacWebViewNavigationState.Completed;
        NavigationCompleted?.Invoke(new MacWebViewNavigationCompletedEventArgs(uri, isSuccess: true, httpStatusCode: 200, errorMessage: null));
        InvalidateVisual();
        return true;
    }

    /// <summary>
    /// Loads inline HTML markup into the web view, extracting <c>&lt;title&gt;...&lt;/title&gt;</c>
    /// via fast zero-regex search, recording a history entry, and raising navigation events.
    /// </summary>
    /// <param name="html">HTML document or fragment markup.</param>
    /// <param name="baseUri">Optional absolute base URI associated with the document.</param>
    /// <returns><see langword="true"/> if navigation started or completed; <see langword="false"/> if cancelled or disposed.</returns>
    public bool NavigateToString(string html, Uri? baseUri = null)
    {
        if (_isWebViewDisposed)
            return false;

        if (baseUri != null && (!baseUri.IsAbsoluteUri || !IsSupportedScheme(baseUri.Scheme)))
            return false;

        string content = html ?? string.Empty;
        var startingArgs = new MacWebViewNavigationStartingEventArgs(baseUri, isHtmlString: true);
        NavigationStarting?.Invoke(startingArgs);
        if (startingArgs.Cancel)
            return false;

        string extractedTitle = ExtractHtmlTitle(content);
        string resolvedTitle = extractedTitle.Length > 0
            ? extractedTitle
            : (baseUri != null ? DeriveTitleFromUri(baseUri) : string.Empty);

        Uri? previousSource = _source;
        _source = baseUri;
        _htmlContent = content;
        _cachedPlainTextPreview = ExtractPlainTextPreview(content);
        _navigationState = MacWebViewNavigationState.Navigating;

        PushHistoryEntry(new HistoryEntry(baseUri, content, resolvedTitle));

        if (!UriEquals(previousSource, _source))
            SourceChanged?.Invoke(_source);

        if (_adapter != null)
        {
            if (resolvedTitle.Length > 0)
                SetDocumentTitle(resolvedTitle);

            _hasPendingProgrammaticNavigation = true;
            _suppressAdapterNavigationStarting = true;
            try
            {
                _adapter.NavigateToString(content);
            }
            finally
            {
                _suppressAdapterNavigationStarting = false;
            }

            InvalidateVisual();
            return true;
        }

        // Headless / offline deterministic completion
        SetDocumentTitle(resolvedTitle);
        _navigationState = MacWebViewNavigationState.Completed;
        NavigationCompleted?.Invoke(new MacWebViewNavigationCompletedEventArgs(baseUri, isSuccess: true, httpStatusCode: 200, errorMessage: null));
        InvalidateVisual();
        return true;
    }

    /// <summary>
    /// Navigates backward one step in the session history when <see cref="CanGoBack"/> is <see langword="true"/>.
    /// </summary>
    /// <returns><see langword="true"/> if backward navigation proceeded; otherwise <see langword="false"/>.</returns>
    public bool GoBack()
    {
        if (_isWebViewDisposed || !CanGoBack)
            return false;

        return NavigateHistoryTo(_historyIndex - 1, isBack: true);
    }

    /// <summary>
    /// Navigates forward one step in the session history when <see cref="CanGoForward"/> is <see langword="true"/>.
    /// </summary>
    /// <returns><see langword="true"/> if forward navigation proceeded; otherwise <see langword="false"/>.</returns>
    public bool GoForward()
    {
        if (_isWebViewDisposed || !CanGoForward)
            return false;

        return NavigateHistoryTo(_historyIndex + 1, isBack: false);
    }

    /// <summary>
    /// Reloads the active document or URI.
    /// </summary>
    public void Reload()
    {
        if (_isWebViewDisposed)
            return;

        if (_source == null && _htmlContent == null && _historyIndex < 0)
        {
            if (_adapter != null)
                _adapter.Reload();
            return;
        }

        bool isHtml = _htmlContent != null;
        var startingArgs = new MacWebViewNavigationStartingEventArgs(_source, isHtmlString: isHtml);
        NavigationStarting?.Invoke(startingArgs);
        if (startingArgs.Cancel)
            return;

        _navigationState = MacWebViewNavigationState.Navigating;
        InvalidateVisual();

        if (_adapter != null)
        {
            _hasPendingProgrammaticNavigation = true;
            _suppressAdapterNavigationStarting = true;
            try
            {
                _adapter.Reload();
            }
            finally
            {
                _suppressAdapterNavigationStarting = false;
            }
            return;
        }

        _navigationState = MacWebViewNavigationState.Completed;
        NavigationCompleted?.Invoke(new MacWebViewNavigationCompletedEventArgs(_source, isSuccess: true, httpStatusCode: 200, errorMessage: null));
        InvalidateVisual();
    }

    /// <summary>
    /// Stops any active navigation and transitions <see cref="NavigationState"/> from
    /// <see cref="MacWebViewNavigationState.Navigating"/> back to <see cref="MacWebViewNavigationState.Idle"/>.
    /// </summary>
    public void Stop()
    {
        if (_isWebViewDisposed)
            return;

        _adapter?.Stop();
        _hasPendingProgrammaticNavigation = false;

        if (_navigationState == MacWebViewNavigationState.Navigating)
        {
            _navigationState = MacWebViewNavigationState.Idle;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Executes JavaScript asynchronously inside the active page.
    /// Delegates to <see cref="Adapter"/> when attached; in headless/offline mode deterministically evaluates
    /// common expressions such as <c>"document.title"</c>, <c>"window.location.href"</c>, string/boolean/numeric literals,
    /// and arithmetic expressions (for example <c>"1+1"</c>), returning <c>"null"</c> for unrecognized scripts.
    /// </summary>
    /// <param name="script">JavaScript source expression to evaluate.</param>
    /// <param name="cancellationToken">Optional cancellation token.</param>
    /// <returns>The JSON-encoded script evaluation result.</returns>
    public Task<string?> ExecuteScriptAsync(string script, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<string?>(cancellationToken);

        if (_isWebViewDisposed)
            return Task.FromResult<string?>("null");

        string normalizedScript = script ?? string.Empty;
        if (_adapter != null)
            return _adapter.ExecuteScriptAsync(normalizedScript, cancellationToken);

        string result = EvaluateHeadlessScript(normalizedScript);
        return Task.FromResult<string?>(result);
    }

    /// <summary>
    /// Posts a string message to the hosted web document.
    /// Delegates to <see cref="Adapter"/> when attached, or raises <see cref="WebMessageReceived"/>
    /// as a deterministic loopback in headless/offline mode.
    /// </summary>
    /// <param name="message">String message payload.</param>
    public void PostWebMessageAsString(string message)
    {
        if (_isWebViewDisposed)
            return;

        string payload = message ?? string.Empty;
        if (_adapter != null)
        {
            _adapter.PostWebMessageAsString(payload);
            return;
        }

        WebMessageReceived?.Invoke(new MacWebViewWebMessageReceivedEventArgs(payload, _source));
    }

    /// <inheritdoc />
    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Pane;

    /// <inheritdoc />
    public override string GetAccessibilityName()
    {
        if (AccessibilityName is not null && AccessibilityName.Length > 0)
            return AccessibilityName;
        if (_documentTitle.Length > 0)
            return _documentTitle;
        if (Name is not null && Name.Length > 0)
            return Name;
        return PlaceholderText;
    }

    /// <inheritdoc />
    public override string? GetAccessibilityValue()
    {
        if (_source != null)
            return _source.AbsoluteUri;
        if (_htmlContent != null)
            return "Inline HTML";
        return null;
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree()
    {
        EnsureChromePaddingSynced();

        if (_adapter != null && !_isWebViewDisposed)
        {
            SubscribeAdapter(_adapter);
            IntPtr nativeHandle = _adapter.NativeHandle;
            if (nativeHandle != IntPtr.Zero && ChildHandle != nativeHandle)
            {
                ChildHandle = nativeHandle;
            }
        }

        base.OnAttachedToVisualTree();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree()
    {
        _hoveredChromeButton = ChromeButtonKind.None;
        _pressedChromeButton = ChromeButtonKind.None;
        Cursor = MacCursorType.Arrow;

        UnsubscribeAdapter(_adapter);
        base.OnDetachedFromVisualTree();
    }

    /// <inheritdoc />
    protected override void ArrangeOverride(MacRect bounds)
    {
        EnsureChromePaddingSynced();
        base.ArrangeOverride(bounds);
    }

    /// <inheritdoc />
    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (!_showAddressChrome)
        {
            if (_hoveredChromeButton != ChromeButtonKind.None)
            {
                _hoveredChromeButton = ChromeButtonKind.None;
                InvalidateVisual();
            }
            Cursor = MacCursorType.Arrow;
            return;
        }

        ChromeButtonKind hit = HitTestChromeButton(e.Position);
        if (hit != ChromeButtonKind.None && !IsChromeButtonEnabled(hit))
            hit = ChromeButtonKind.None;

        Cursor = hit != ChromeButtonKind.None ? MacCursorType.Hand : MacCursorType.Arrow;

        if (_hoveredChromeButton != hit)
        {
            _hoveredChromeButton = hit;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerExited(MacPointerEventArgs e)
    {
        base.OnPointerExited(e);

        Cursor = MacCursorType.Arrow;
        if (_hoveredChromeButton != ChromeButtonKind.None)
        {
            _hoveredChromeButton = ChromeButtonKind.None;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        base.OnPointerPressed(e);

        if (!IsEnabled)
            return;

        if (e.Button == MacPointerButton.XButton1 && CanGoBack)
        {
            GoBack();
            e.Handled = true;
            return;
        }

        if (e.Button == MacPointerButton.XButton2 && CanGoForward)
        {
            GoForward();
            e.Handled = true;
            return;
        }

        if (!_showAddressChrome || e.Button != MacPointerButton.Left)
            return;

        ChromeButtonKind hit = HitTestChromeButton(e.Position);
        if (hit != ChromeButtonKind.None && IsChromeButtonEnabled(hit))
        {
            _pressedChromeButton = hit;
            _hoveredChromeButton = hit;
            e.Handled = true;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        base.OnPointerReleased(e);

        if (_pressedChromeButton == ChromeButtonKind.None)
            return;

        ChromeButtonKind pressed = _pressedChromeButton;
        _pressedChromeButton = ChromeButtonKind.None;
        ChromeButtonKind released = HitTestChromeButton(e.Position);
        e.Handled = true;
        InvalidateVisual();

        if (released == pressed && IsEnabled && IsChromeButtonEnabled(pressed))
        {
            switch (pressed)
            {
                case ChromeButtonKind.Back:
                    GoBack();
                    break;
                case ChromeButtonKind.Forward:
                    GoForward();
                    break;
                case ChromeButtonKind.Reload:
                    if (IsLoading)
                        Stop();
                    else
                        Reload();
                    break;
            }
        }
    }

    /// <inheritdoc />
    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();

        if (_pressedChromeButton != ChromeButtonKind.None || _hoveredChromeButton != ChromeButtonKind.None)
        {
            _pressedChromeButton = ChromeButtonKind.None;
            _hoveredChromeButton = ChromeButtonKind.None;
            Cursor = MacCursorType.Arrow;
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void OnRender(IMacCanvas canvas)
    {
        EnsureChromePaddingSynced();
        SyncNativeHost();

        MacRect outer = GetOuterSurfaceRect();
        if (outer.IsEmpty)
            return;

        MacTheme theme = EffectiveTheme;
        MacCornerRadius outerCorner = new(CornerRadius);
        ChromeLayout layout = ComputeChromeLayout(outer);

        if (IsHandleAttached)
        {
            if (_showAddressChrome && !layout.ChromeRect.IsEmpty)
            {
                canvas.Save();
                try
                {
                    canvas.ClipRoundRect(outer, outerCorner, squircle: true);
                    DrawAddressChrome(canvas, theme, layout);
                }
                finally
                {
                    canvas.Restore();
                }
            }

            // Crisp hairline outer rim around the embedded native surface (+ optional Safari top chrome)
            canvas.DrawRoundRect(
                outer,
                outerCorner,
                fill: null,
                stroke: ApplyElementOpacity(theme.BorderLow),
                strokeWidth: 1f,
                squircle: true);
            return;
        }

        // Authentic macOS Safari-inspired offline/headless surface card
        MacColor surfaceFill = theme.IsLiquidGlass
            ? theme.CardBackground
            : (theme.IsDark ? MacColor.FromHex("#1D1F25") : MacColor.FromHex("#FFFFFF"));

        canvas.DrawRoundRect(
            outer,
            outerCorner,
            new MacSolidBrush(ApplyElementOpacity(surfaceFill)),
            stroke: null,
            strokeWidth: 0f,
            squircle: true);

        canvas.Save();
        try
        {
            canvas.ClipRoundRect(outer, outerCorner, squircle: true);

            if (_showAddressChrome && !layout.ChromeRect.IsEmpty)
            {
                DrawAddressChrome(canvas, theme, layout);
            }

            if (!layout.ViewportRect.IsEmpty)
            {
                DrawHeadlessSurfaceContent(canvas, theme, layout.ViewportRect);
            }
        }
        finally
        {
            canvas.Restore();
        }

        // Crisp outer squircle hairline border on top so corner anti-aliasing stays razor sharp
        canvas.DrawRoundRect(
            outer,
            outerCorner,
            fill: null,
            stroke: ApplyElementOpacity(theme.BorderMid),
            strokeWidth: 1f,
            squircle: true);
    }

    /// <summary>
    /// Unsubscribes from any attached <see cref="IMacWebViewAdapter"/> and detaches the embedded native child handle.
    /// </summary>
    public new void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Releases managed and unmanaged resources held by this <see cref="MacWebView"/>.
    /// </summary>
    /// <param name="disposing"><see langword="true"/> when called deterministically from <see cref="Dispose()"/>.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (_isWebViewDisposed)
            return;

        _isWebViewDisposed = true;
        if (disposing)
        {
            _hoveredChromeButton = ChromeButtonKind.None;
            _pressedChromeButton = ChromeButtonKind.None;
            _hasPendingProgrammaticNavigation = false;
            UnsubscribeAdapter(_adapter);
            _adapter = null;
            base.Dispose();
        }
    }

    private bool NavigateHistoryTo(int targetIndex, bool isBack)
    {
        if (targetIndex < 0 || targetIndex >= _history.Count)
            return false;

        HistoryEntry target = _history[targetIndex];
        var startingArgs = new MacWebViewNavigationStartingEventArgs(target.Uri, isHtmlString: target.IsHtmlString);
        NavigationStarting?.Invoke(startingArgs);
        if (startingArgs.Cancel)
            return false;

        _historyIndex = targetIndex;
        Uri? previousSource = _source;
        _source = target.Uri;
        _htmlContent = target.HtmlContent;
        _cachedPlainTextPreview = target.HtmlContent != null ? ExtractPlainTextPreview(target.HtmlContent) : string.Empty;
        _navigationState = MacWebViewNavigationState.Navigating;

        if (!UriEquals(previousSource, _source))
            SourceChanged?.Invoke(_source);

        if (_adapter != null)
        {
            _hasPendingProgrammaticNavigation = true;
            _suppressAdapterNavigationStarting = true;
            try
            {
                if (isBack)
                    _adapter.GoBack();
                else
                    _adapter.GoForward();
            }
            finally
            {
                _suppressAdapterNavigationStarting = false;
            }

            InvalidateVisual();
            return true;
        }

        if (_htmlContent == null && target.Uri != null && string.Equals(target.Uri.Scheme, "data", StringComparison.OrdinalIgnoreCase))
        {
            string? dataHtml = TryExtractHtmlFromDataUri(target.Uri);
            if (dataHtml != null)
                _cachedPlainTextPreview = ExtractPlainTextPreview(dataHtml);
        }

        SetDocumentTitle(target.Title);
        _navigationState = MacWebViewNavigationState.Completed;
        NavigationCompleted?.Invoke(new MacWebViewNavigationCompletedEventArgs(target.Uri, isSuccess: true, httpStatusCode: 200, errorMessage: null));
        InvalidateVisual();
        return true;
    }

    private void PushHistoryEntry(HistoryEntry entry)
    {
        if (_historyIndex >= 0 && _historyIndex < _history.Count - 1)
        {
            _history.RemoveRange(_historyIndex + 1, _history.Count - (_historyIndex + 1));
        }

        _history.Add(entry);
        if (_history.Count > MaxHistoryEntries)
        {
            int overflow = _history.Count - MaxHistoryEntries;
            _history.RemoveRange(0, overflow);
        }

        _historyIndex = _history.Count - 1;
    }

    private void UpdateCurrentHistoryTitle(string title)
    {
        if (_historyIndex >= 0 && _historyIndex < _history.Count)
        {
            _history[_historyIndex] = _history[_historyIndex].WithTitle(title);
        }
    }

    private void SetDocumentTitle(string? title)
    {
        string normalized = title ?? string.Empty;
        if (string.Equals(_documentTitle, normalized, StringComparison.Ordinal))
            return;

        _documentTitle = normalized;
        DocumentTitleChanged?.Invoke(_documentTitle);
        InvalidateVisual();
    }

    private void SubscribeAdapter(IMacWebViewAdapter adapter)
    {
        if (_isAdapterSubscribed)
            return;

        adapter.NavigationStarting += OnAdapterNavigationStarting;
        adapter.NavigationCompleted += OnAdapterNavigationCompleted;
        adapter.DocumentTitleChanged += OnAdapterDocumentTitleChanged;
        adapter.WebMessageReceived += OnAdapterWebMessageReceived;
        _isAdapterSubscribed = true;
    }

    private void UnsubscribeAdapter(IMacWebViewAdapter? adapter)
    {
        if (adapter == null || !_isAdapterSubscribed)
            return;

        adapter.NavigationStarting -= OnAdapterNavigationStarting;
        adapter.NavigationCompleted -= OnAdapterNavigationCompleted;
        adapter.DocumentTitleChanged -= OnAdapterDocumentTitleChanged;
        adapter.WebMessageReceived -= OnAdapterWebMessageReceived;
        _isAdapterSubscribed = false;
    }

    private void OnAdapterNavigationStarting(MacWebViewNavigationStartingEventArgs e)
    {
        if (_isWebViewDisposed || e == null)
            return;

        if (_suppressAdapterNavigationStarting)
            return;

        NavigationStarting?.Invoke(e);
        if (!e.Cancel)
        {
            _navigationState = MacWebViewNavigationState.Navigating;
            InvalidateVisual();
        }
    }

    private void OnAdapterNavigationCompleted(MacWebViewNavigationCompletedEventArgs e)
    {
        if (_isWebViewDisposed || e == null)
            return;

        _navigationState = e.IsSuccess
            ? MacWebViewNavigationState.Completed
            : MacWebViewNavigationState.Failed;

        if (e.Uri != null && !UriEquals(_source, e.Uri))
        {
            _source = e.Uri;
            _htmlContent = null;
            _cachedPlainTextPreview = string.Empty;

            if (_hasPendingProgrammaticNavigation && _historyIndex >= 0 && _historyIndex < _history.Count)
            {
                _history[_historyIndex] = _history[_historyIndex].WithUri(e.Uri);
            }
            else
            {
                PushHistoryEntry(new HistoryEntry(e.Uri, htmlContent: null, DeriveTitleFromUri(e.Uri)));
            }

            SourceChanged?.Invoke(_source);
        }

        _hasPendingProgrammaticNavigation = false;
        NavigationCompleted?.Invoke(e);
        InvalidateVisual();
    }

    private void OnAdapterDocumentTitleChanged(string title)
    {
        if (_isWebViewDisposed)
            return;

        string normalized = title ?? string.Empty;
        UpdateCurrentHistoryTitle(normalized);
        SetDocumentTitle(normalized);
    }

    private void OnAdapterWebMessageReceived(MacWebViewWebMessageReceivedEventArgs e)
    {
        if (_isWebViewDisposed || e == null)
            return;

        WebMessageReceived?.Invoke(e);
    }

    private void ApplyEffectivePadding(bool syncNativeHost)
    {
        MacThickness effective = _showAddressChrome
            ? new MacThickness(
                _userPadding.Left,
                _userPadding.Top + AddressChromeHeight,
                _userPadding.Right,
                _userPadding.Bottom)
            : _userPadding;

        _lastAppliedBasePadding = effective;
        if (base.Padding != effective)
        {
            base.Padding = effective;
        }

        if (syncNativeHost)
        {
            SyncNativeHost();
        }
    }

    private void EnsureChromePaddingSynced()
    {
        if (base.Padding != _lastAppliedBasePadding)
        {
            _userPadding = base.Padding;
            ApplyEffectivePadding(syncNativeHost: false);
        }
    }

    private MacRect GetOuterSurfaceRect()
    {
        EnsureChromePaddingSynced();
        return Bounds.Deflate(_userPadding);
    }

    private ChromeLayout ComputeChromeLayout(MacRect outer)
    {
        if (!_showAddressChrome || outer.IsEmpty)
        {
            return new ChromeLayout(
                MacRect.Empty,
                MacRect.Empty,
                MacRect.Empty,
                MacRect.Empty,
                MacRect.Empty,
                outer);
        }

        float chromeH = Math.Min(AddressChromeHeight, outer.Height);
        MacRect chromeRect = new(outer.X, outer.Y, outer.Width, chromeH);
        MacRect viewportRect = new(outer.X, outer.Y + chromeH, outer.Width, Math.Max(0f, outer.Height - chromeH));

        if (chromeH < 20f || outer.Width < 72f)
        {
            return new ChromeLayout(chromeRect, MacRect.Empty, MacRect.Empty, MacRect.Empty, MacRect.Empty, viewportRect);
        }

        const float padX = 8f;
        const float btnSize = 24f;
        const float btnGap = 3f;
        float btnY = chromeRect.Y + (chromeRect.Height - btnSize) * 0.5f;

        MacRect backRect = new(chromeRect.X + padX, btnY, btnSize, btnSize);
        MacRect forwardRect = new(backRect.Right + btnGap, btnY, btnSize, btnSize);
        MacRect reloadRect = new(chromeRect.Right - padX - btnSize, btnY, btnSize, btnSize);

        float pillLeft = forwardRect.Right + 8f;
        float pillRight = reloadRect.Left - 8f;
        float pillWidth = pillRight - pillLeft;
        float pillHeight = Math.Min(24f, chromeRect.Height - 8f);
        float pillY = chromeRect.Y + (chromeRect.Height - pillHeight) * 0.5f;

        MacRect urlPillRect = pillWidth >= 40f && pillHeight >= 14f
            ? new MacRect(pillLeft, pillY, pillWidth, pillHeight)
            : MacRect.Empty;

        return new ChromeLayout(chromeRect, backRect, forwardRect, reloadRect, urlPillRect, viewportRect);
    }

    private ChromeButtonKind HitTestChromeButton(MacPoint point)
    {
        if (!_showAddressChrome || Bounds.IsEmpty)
            return ChromeButtonKind.None;

        ChromeLayout layout = ComputeChromeLayout(GetOuterSurfaceRect());
        if (layout.ChromeRect.IsEmpty || !layout.ChromeRect.Contains(point))
            return ChromeButtonKind.None;

        if (!layout.BackRect.IsEmpty && layout.BackRect.Contains(point))
            return ChromeButtonKind.Back;
        if (!layout.ForwardRect.IsEmpty && layout.ForwardRect.Contains(point))
            return ChromeButtonKind.Forward;
        if (!layout.ReloadRect.IsEmpty && layout.ReloadRect.Contains(point))
            return ChromeButtonKind.Reload;

        return ChromeButtonKind.None;
    }

    private bool IsChromeButtonEnabled(ChromeButtonKind button) =>
        button switch
        {
            ChromeButtonKind.Back => IsEnabled && CanGoBack,
            ChromeButtonKind.Forward => IsEnabled && CanGoForward,
            ChromeButtonKind.Reload => IsEnabled && (_source != null || _htmlContent != null || _adapter != null || IsLoading),
            _ => false
        };

    private void DrawAddressChrome(IMacCanvas canvas, MacTheme theme, ChromeLayout layout)
    {
        MacColor barFill = theme.IsDark
            ? MacColor.FromRgba(38, 40, 46, 0.94)
            : MacColor.FromRgba(246, 247, 250, 0.96);

        canvas.DrawRect(layout.ChromeRect, new MacSolidBrush(ApplyElementOpacity(barFill)));

        // Bottom hairline divider
        canvas.DrawLine(
            new MacPoint(layout.ChromeRect.Left, layout.ChromeRect.Bottom - 0.5f),
            new MacPoint(layout.ChromeRect.Right, layout.ChromeRect.Bottom - 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        // Sleek Safari-style loading accent bar along the bottom edge while navigating
        if (IsLoading && layout.ChromeRect.Width > 8f)
        {
            float progressW = layout.ChromeRect.Width * 0.62f;
            canvas.DrawRect(
                new MacRect(layout.ChromeRect.X, layout.ChromeRect.Bottom - 2f, progressW, 2f),
                new MacSolidBrush(ApplyElementOpacity(theme.AccentColor)));
        }

        if (!layout.BackRect.IsEmpty)
            DrawChromeButton(canvas, theme, layout.BackRect, ChromeButtonKind.Back, MacIconGlyph.ChevronLeft);
        if (!layout.ForwardRect.IsEmpty)
            DrawChromeButton(canvas, theme, layout.ForwardRect, ChromeButtonKind.Forward, MacIconGlyph.ChevronRight);
        if (!layout.ReloadRect.IsEmpty)
            DrawChromeButton(canvas, theme, layout.ReloadRect, ChromeButtonKind.Reload, IsLoading ? MacIconGlyph.Close : MacIconGlyph.Refresh);

        if (!layout.UrlPillRect.IsEmpty)
        {
            MacColor pillFill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.08)
                : MacColor.FromRgba(0, 0, 0, 0.055);

            canvas.DrawRoundRect(
                layout.UrlPillRect,
                new MacCornerRadius(7f),
                new MacSolidBrush(ApplyElementOpacity(pillFill)),
                stroke: ApplyElementOpacity(theme.BorderLow),
                strokeWidth: 0.75f,
                squircle: true);

            bool isHttps = _source != null && string.Equals(_source.Scheme, "https", StringComparison.OrdinalIgnoreCase);
            float iconSize = 11f;
            float iconX = layout.UrlPillRect.X + 8f;
            float iconY = layout.UrlPillRect.CenterY - iconSize * 0.5f;
            MacRect iconRect = new(iconX, iconY, iconSize, iconSize);
            MacColor iconColor = isHttps
                ? (theme.IsDark ? MacColor.FromHex("#30D158") : MacColor.FromHex("#248A3D"))
                : theme.SecondaryLabelColor;

            MacGlyphPaths.DrawGlyph(
                canvas,
                isHttps ? MacIconGlyph.Lock : MacIconGlyph.Globe,
                iconRect,
                ApplyElementOpacity(iconColor),
                strokeWidth: 1.45f);

            string addressText = GetDisplayAddressText();
            MacRect textRect = new(
                iconRect.Right + 6f,
                layout.UrlPillRect.Y,
                Math.Max(0f, layout.UrlPillRect.Right - (iconRect.Right + 14f)),
                layout.UrlPillRect.Height);

            if (textRect.Width > 8f)
            {
                MacTextStyle addressStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Caption1,
                    ApplyElementOpacity(theme.LabelColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 11.5f,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };
                canvas.DrawText(addressText, textRect, addressStyle);
            }
        }
    }

    private void DrawChromeButton(
        IMacCanvas canvas,
        MacTheme theme,
        MacRect rect,
        ChromeButtonKind kind,
        MacIconGlyph glyph)
    {
        bool enabled = IsChromeButtonEnabled(kind);
        bool isPressed = enabled && _pressedChromeButton == kind;
        bool isHovered = enabled && _hoveredChromeButton == kind;

        if (isPressed || isHovered)
        {
            MacColor bg = isPressed ? theme.ControlPressedBackground : theme.ControlHoverBackground;
            canvas.DrawRoundRect(
                rect,
                new MacCornerRadius(6f),
                new MacSolidBrush(ApplyElementOpacity(bg)),
                stroke: null,
                strokeWidth: 0f,
                squircle: true);
        }

        MacColor glyphColor = enabled ? theme.LabelColor : theme.TertiaryLabelColor;
        MacGlyphPaths.DrawGlyph(
            canvas,
            glyph,
            rect.Deflate(5.5f),
            ApplyElementOpacity(glyphColor),
            strokeWidth: 1.55f);
    }

    private void DrawHeadlessSurfaceContent(IMacCanvas canvas, MacTheme theme, MacRect viewport)
    {
        if (viewport.Width < 24f || viewport.Height < 24f)
            return;

        canvas.Save();
        try
        {
            canvas.ClipRect(viewport);

            bool hasSnippet = _cachedPlainTextPreview.Length > 0;
            float padX = Math.Min(20f, Math.Max(10f, viewport.Width * 0.06f));
            float contentW = Math.Max(0f, viewport.Width - padX * 2f);
            float badgeSize = Math.Min(38f, Math.Max(20f, Math.Min(viewport.Width, viewport.Height) * 0.22f));

            float estimatedBlockH = badgeSize + 10f + 20f + 6f + 22f + (hasSnippet ? 64f : 22f);
            float startY = viewport.Y + Math.Max(12f, (viewport.Height - estimatedBlockH) * (hasSnippet ? 0.34f : 0.46f));

            // 1. Subtle Safari globe icon badge
            MacRect badgeRect = new(viewport.CenterX - badgeSize * 0.5f, startY, badgeSize, badgeSize);
            MacColor badgeFill = theme.AccentColor.WithOpacity(theme.IsDark ? 0.16 : 0.10);
            MacColor badgeBorder = theme.AccentColor.WithOpacity(theme.IsDark ? 0.32 : 0.24);
            canvas.DrawRoundRect(
                badgeRect,
                new MacCornerRadius(badgeSize * 0.28f),
                new MacSolidBrush(ApplyElementOpacity(badgeFill)),
                stroke: ApplyElementOpacity(badgeBorder),
                strokeWidth: 0.9f,
                squircle: true);

            MacGlyphPaths.DrawGlyph(
                canvas,
                MacIconGlyph.Globe,
                badgeRect.Deflate(badgeSize * 0.22f),
                ApplyElementOpacity(theme.AccentColor),
                strokeWidth: 1.55f);

            float cursorY = badgeRect.Bottom + 10f;

            // 2. Document title
            string displayTitle = _documentTitle.Length > 0
                ? _documentTitle
                : (_source != null ? DeriveTitleFromUri(_source) : PlaceholderText);

            if (displayTitle.Length > 0 && cursorY + 18f <= viewport.Bottom)
            {
                MacTextStyle titleStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Headline,
                    ApplyElementOpacity(theme.LabelColor),
                    MacTextAlignment.Center) with
                {
                    FontSize = 14f,
                    Weight = MacFontWeight.SemiBold,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                canvas.DrawText(
                    displayTitle,
                    new MacRect(viewport.X + padX, cursorY, contentW, 20f),
                    titleStyle);
                cursorY += 24f;
            }

            // 3. Source URL badge pill
            string urlBadgeText = GetDisplayAddressText();
            if (urlBadgeText.Length > 0 && cursorY + 22f <= viewport.Bottom && contentW > 28f)
            {
                MacTextStyle badgeStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Caption1,
                    ApplyElementOpacity(theme.SecondaryLabelColor),
                    MacTextAlignment.Center) with
                {
                    FontSize = 11f,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                MacSize measuredUrl = canvas.MeasureText(urlBadgeText, badgeStyle, contentW - 20f);
                float pillW = Math.Min(contentW, Math.Max(72f, measuredUrl.Width + 22f));
                const float pillH = 22f;
                MacRect pillRect = new(viewport.CenterX - pillW * 0.5f, cursorY, pillW, pillH);

                MacColor pillBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.065)
                    : MacColor.FromRgba(0, 0, 0, 0.042);

                canvas.DrawRoundRect(
                    pillRect,
                    new MacCornerRadius(pillH * 0.5f),
                    new MacSolidBrush(ApplyElementOpacity(pillBg)),
                    stroke: ApplyElementOpacity(theme.BorderLow),
                    strokeWidth: 0.75f,
                    squircle: true);

                canvas.DrawText(
                    urlBadgeText,
                    new MacRect(pillRect.X + 10f, pillRect.Y, Math.Max(0f, pillRect.Width - 20f), pillRect.Height),
                    badgeStyle);

                cursorY = pillRect.Bottom + 10f;
            }

            // 4. Plain-text preview snippet extracted from HtmlContent (or status caption)
            float remainingH = viewport.Bottom - cursorY - 10f;
            if (hasSnippet && remainingH >= 28f && contentW >= 60f)
            {
                float snippetW = Math.Min(contentW, 440f);
                float snippetH = Math.Min(remainingH, 92f);
                MacRect snippetCard = new(viewport.CenterX - snippetW * 0.5f, cursorY, snippetW, snippetH);

                MacColor snippetBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.035)
                    : MacColor.FromRgba(0, 0, 0, 0.025);

                canvas.DrawRoundRect(
                    snippetCard,
                    new MacCornerRadius(8f),
                    new MacSolidBrush(ApplyElementOpacity(snippetBg)),
                    stroke: ApplyElementOpacity(theme.BorderLow),
                    strokeWidth: 0.75f,
                    squircle: true);

                MacTextStyle snippetStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Subheadline,
                    ApplyElementOpacity(theme.SecondaryLabelColor),
                    MacTextAlignment.Start) with
                {
                    FontSize = 11.5f,
                    LineHeight = 16f,
                    VerticalAlignment = MacVerticalAlignment.Top,
                    Trimming = MacTextTrimming.CharacterEllipsis,
                    WordWrap = true
                };

                canvas.DrawText(
                    _cachedPlainTextPreview,
                    snippetCard.Deflate(new MacThickness(10f, 8f)),
                    snippetStyle);
            }
            else if (remainingH >= 16f && contentW >= 40f)
            {
                string statusText = GetHeadlessStatusCaption();
                MacTextStyle statusStyle = theme.Typography.GetStyle(
                    MacTypographyRole.Caption1,
                    ApplyElementOpacity(theme.TertiaryLabelColor),
                    MacTextAlignment.Center) with
                {
                    FontSize = 10.5f,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                canvas.DrawText(
                    statusText,
                    new MacRect(viewport.X + padX, cursorY, contentW, 16f),
                    statusStyle);
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private string GetDisplayAddressText()
    {
        if (_source != null)
            return _source.AbsoluteUri;
        if (_htmlContent != null)
            return "Inline HTML";
        return "about:blank";
    }

    private string GetHeadlessStatusCaption()
    {
        string stateText = _navigationState switch
        {
            MacWebViewNavigationState.Navigating => "Loading...",
            MacWebViewNavigationState.Failed => "Navigation failed",
            MacWebViewNavigationState.Completed => "Offline preview",
            _ => "Headless preview"
        };

        if (!MathHelper.Approximately(_zoomFactor, 1.0d))
        {
            int percent = (int)Math.Round(_zoomFactor * 100.0d);
            return stateText + " · " + percent.ToString(CultureInfo.InvariantCulture) + "%";
        }

        return stateText;
    }

    // -------------------------------------------------------------------------
    // URL normalization, zero-regex HTML extraction & headless script evaluator
    // -------------------------------------------------------------------------

    private static bool IsSupportedScheme(string? scheme) =>
        string.Equals(scheme, "http", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(scheme, "https", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(scheme, "file", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(scheme, "about", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(scheme, "data", StringComparison.OrdinalIgnoreCase);

    private static bool TryNormalizeUri(string? rawUrl, out Uri? uri)
    {
        uri = null;
        if (rawUrl is null)
            return false;

        string trimmed = rawUrl.Trim();
        if (trimmed.Length == 0)
            return false;

        int colonIndex = trimmed.IndexOf(':');
        if (colonIndex > 0)
        {
            string prefix = trimmed.Substring(0, colonIndex);
            if (IsSupportedScheme(prefix))
            {
                if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? parsed) || parsed == null)
                    return false;

                if ((string.Equals(parsed.Scheme, "http", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(parsed.Scheme, "https", StringComparison.OrdinalIgnoreCase)) &&
                    string.IsNullOrEmpty(parsed.Host))
                {
                    return false;
                }

                uri = parsed;
                return true;
            }

            // Explicit unsupported scheme such as ftp:// or javascript:
            if (trimmed.IndexOf("://", StringComparison.Ordinal) == colonIndex ||
                !LooksLikeBareHostPort(trimmed, colonIndex))
            {
                return false;
            }
        }
        else if (colonIndex == 0)
        {
            return false;
        }

        // Bare host normalization (e.g. "example.com" or "localhost:8080/app" -> "https://...")
        if (ContainsWhitespace(trimmed))
            return false;

        char first = trimmed[0];
        if (first == '/' || first == '\\' || first == '.' || first == '?' || first == '#')
            return false;

        if (!Uri.TryCreate("https://" + trimmed, UriKind.Absolute, out Uri? normalized) ||
            normalized == null ||
            string.IsNullOrEmpty(normalized.Host) ||
            normalized.HostNameType == UriHostNameType.Unknown)
        {
            return false;
        }

        uri = normalized;
        return true;
    }

    private static bool LooksLikeBareHostPort(string text, int colonIndex)
    {
        int portStart = colonIndex + 1;
        if (portStart >= text.Length)
            return false;

        int digits = 0;
        for (int i = portStart; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '/' || c == '?' || c == '#')
                break;
            if (c < '0' || c > '9')
                return false;
            digits++;
            if (digits > 5)
                return false;
        }

        if (digits == 0)
            return false;

        string portStr = text.Substring(portStart, digits);
        return int.TryParse(portStr, NumberStyles.None, CultureInfo.InvariantCulture, out int port) &&
               port >= 1 &&
               port <= 65535;
    }

    private static bool ContainsWhitespace(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            if (char.IsWhiteSpace(value[i]))
                return true;
        }

        return false;
    }

    private static bool UriEquals(Uri? a, Uri? b)
    {
        if (ReferenceEquals(a, b))
            return true;
        if (a == null || b == null)
            return false;
        return string.Equals(a.AbsoluteUri, b.AbsoluteUri, StringComparison.Ordinal);
    }

    private static string DeriveTitleFromUri(Uri uri)
    {
        if (string.Equals(uri.Scheme, "about", StringComparison.OrdinalIgnoreCase))
            return uri.AbsoluteUri;

        if (string.Equals(uri.Scheme, "data", StringComparison.OrdinalIgnoreCase))
            return "Data Document";

        if (string.Equals(uri.Scheme, "file", StringComparison.OrdinalIgnoreCase))
        {
            string local = uri.LocalPath;
            if (local.Length > 0)
            {
                int sep = local.LastIndexOfAny(new[] { '/', '\\' });
                if (sep >= 0 && sep + 1 < local.Length)
                    return local.Substring(sep + 1);
                return local;
            }
        }

        if (!string.IsNullOrEmpty(uri.Host))
            return uri.Host;

        return uri.AbsoluteUri;
    }

    private static string? TryExtractHtmlFromDataUri(Uri uri)
    {
        string raw = uri.AbsoluteUri;
        int comma = raw.IndexOf(',');
        if (comma < 0 || comma + 1 >= raw.Length)
            return null;

        string header = raw.Substring(0, comma);
        if (header.IndexOf("text/html", StringComparison.OrdinalIgnoreCase) < 0)
            return null;

        if (header.IndexOf(";base64", StringComparison.OrdinalIgnoreCase) >= 0)
            return null;

        string payload = raw.Substring(comma + 1);
        try
        {
            return Uri.UnescapeDataString(payload);
        }
        catch (UriFormatException)
        {
            return payload;
        }
    }

    private static string ExtractHtmlTitle(string html)
    {
        if (html.Length == 0)
            return string.Empty;

#if NET8_0_OR_GREATER
        ReadOnlySpan<char> span = html.AsSpan();
        int searchIndex = 0;
        while (searchIndex < span.Length)
        {
            int relOpen = span.Slice(searchIndex).IndexOf("<title", StringComparison.OrdinalIgnoreCase);
            if (relOpen < 0)
                return string.Empty;

            int openStart = searchIndex + relOpen;
            int afterTagName = openStart + 6;
            if (afterTagName >= span.Length)
                return string.Empty;

            char boundary = span[afterTagName];
            if (boundary != '>' && !char.IsWhiteSpace(boundary) && boundary != '/')
            {
                searchIndex = afterTagName;
                continue;
            }

            int relOpenEnd = span.Slice(afterTagName).IndexOf('>');
            if (relOpenEnd < 0)
                return string.Empty;

            int openEnd = afterTagName + relOpenEnd;
            if (openEnd > afterTagName && span[openEnd - 1] == '/')
            {
                searchIndex = openEnd + 1;
                continue;
            }

            int contentStart = openEnd + 1;
            int relClose = span.Slice(contentStart).IndexOf("</title", StringComparison.OrdinalIgnoreCase);
            if (relClose < 0)
                return string.Empty;

            return DecodeAndCollapseHtmlText(span.Slice(contentStart, relClose).ToString(), maxLength: 256);
        }

        return string.Empty;
#else
        int searchIndex = 0;
        while (searchIndex < html.Length)
        {
            int openStart = html.IndexOf("<title", searchIndex, StringComparison.OrdinalIgnoreCase);
            if (openStart < 0)
                return string.Empty;

            int afterTagName = openStart + 6;
            if (afterTagName >= html.Length)
                return string.Empty;

            char boundary = html[afterTagName];
            if (boundary != '>' && !char.IsWhiteSpace(boundary) && boundary != '/')
            {
                searchIndex = afterTagName;
                continue;
            }

            int openEnd = html.IndexOf('>', afterTagName);
            if (openEnd < 0)
                return string.Empty;

            if (openEnd > afterTagName && html[openEnd - 1] == '/')
            {
                searchIndex = openEnd + 1;
                continue;
            }

            int contentStart = openEnd + 1;
            int closeStart = html.IndexOf("</title", contentStart, StringComparison.OrdinalIgnoreCase);
            if (closeStart < 0)
                return string.Empty;

            string rawTitle = html.Substring(contentStart, closeStart - contentStart);
            return DecodeAndCollapseHtmlText(rawTitle, maxLength: 256);
        }

        return string.Empty;
#endif
    }

    private static string ExtractPlainTextPreview(string? html, int maxLength = 260)
    {
        if (html is null || html.Length == 0 || maxLength <= 0)
            return string.Empty;

        var sb = new StringBuilder(Math.Min(html.Length, maxLength + 16));
        bool pendingSpace = false;
        int i = 0;
        int len = html.Length;

        while (i < len && sb.Length < maxLength + 1)
        {
            char c = html[i];
            if (c == '<')
            {
                // Skip HTML comments <!-- ... -->
                if (i + 3 < len && html[i + 1] == '!' && html[i + 2] == '-' && html[i + 3] == '-')
                {
                    int commentEnd = html.IndexOf("-->", i + 4, StringComparison.Ordinal);
                    i = commentEnd >= 0 ? commentEnd + 3 : len;
                    continue;
                }

                // Skip <script>, <style>, and <title> blocks so only body preview text appears
                if (TrySkipNamedElement(html, i, "script", out int nextIndex) ||
                    TrySkipNamedElement(html, i, "style", out nextIndex) ||
                    TrySkipNamedElement(html, i, "title", out nextIndex))
                {
                    i = nextIndex;
                    if (sb.Length > 0)
                        pendingSpace = true;
                    continue;
                }

                int tagClose = html.IndexOf('>', i + 1);
                if (tagClose < 0)
                    break;

                if (sb.Length > 0)
                    pendingSpace = true;

                i = tagClose + 1;
                continue;
            }

            if (c == '&')
            {
                if (TryDecodeHtmlEntity(html, i, out char decodedChar, out int consumed))
                {
                    AppendCollapsedChar(sb, decodedChar, ref pendingSpace);
                    i += consumed;
                    continue;
                }
            }

            AppendCollapsedChar(sb, c, ref pendingSpace);
            i++;
        }

        if (sb.Length == 0)
            return string.Empty;

        if (sb.Length > maxLength)
        {
            int cut = Math.Max(0, maxLength - 3);
            while (cut > 0 && sb[cut - 1] == ' ')
                cut--;
            return sb.ToString(0, cut) + "...";
        }

        return sb.ToString();
    }

    private static bool TrySkipNamedElement(string html, int startIndex, string tagName, out int nextIndex)
    {
        nextIndex = startIndex;
        int nameLen = tagName.Length;
        if (startIndex + 1 + nameLen >= html.Length)
            return false;

        if (string.Compare(html, startIndex + 1, tagName, 0, nameLen, StringComparison.OrdinalIgnoreCase) != 0)
            return false;

        char boundary = html[startIndex + 1 + nameLen];
        if (boundary != '>' && !char.IsWhiteSpace(boundary) && boundary != '/')
            return false;

        int openEnd = html.IndexOf('>', startIndex + 1 + nameLen);
        if (openEnd < 0)
        {
            nextIndex = html.Length;
            return true;
        }

        if (html[openEnd - 1] == '/')
        {
            nextIndex = openEnd + 1;
            return true;
        }

        string closeTag = "</" + tagName;
        int closePos = html.IndexOf(closeTag, openEnd + 1, StringComparison.OrdinalIgnoreCase);
        if (closePos < 0)
        {
            nextIndex = html.Length;
            return true;
        }

        int closeEnd = html.IndexOf('>', closePos + closeTag.Length);
        nextIndex = closeEnd >= 0 ? closeEnd + 1 : html.Length;
        return true;
    }

    private static string DecodeAndCollapseHtmlText(string raw, int maxLength)
    {
        if (raw.Length == 0)
            return string.Empty;

        var sb = new StringBuilder(Math.Min(raw.Length, maxLength));
        bool pendingSpace = false;
        int i = 0;

        while (i < raw.Length && sb.Length < maxLength)
        {
            char c = raw[i];
            if (c == '&' && TryDecodeHtmlEntity(raw, i, out char decoded, out int consumed))
            {
                AppendCollapsedChar(sb, decoded, ref pendingSpace);
                i += consumed;
                continue;
            }

            AppendCollapsedChar(sb, c, ref pendingSpace);
            i++;
        }

        return sb.ToString();
    }

    private static void AppendCollapsedChar(StringBuilder sb, char c, ref bool pendingSpace)
    {
        if (char.IsWhiteSpace(c) || c == '\u00A0')
        {
            if (sb.Length > 0)
                pendingSpace = true;
            return;
        }

        if (pendingSpace)
        {
            sb.Append(' ');
            pendingSpace = false;
        }

        sb.Append(c);
    }

    private static bool TryDecodeHtmlEntity(string text, int startIndex, out char decoded, out int consumed)
    {
        decoded = '\0';
        consumed = 0;

        int maxSearch = Math.Min(text.Length - 1, startIndex + 10);
        int semi = -1;
        for (int i = startIndex + 1; i <= maxSearch; i++)
        {
            if (text[i] == ';')
            {
                semi = i;
                break;
            }
            if (text[i] == '&' || char.IsWhiteSpace(text[i]))
                return false;
        }

        if (semi <= startIndex + 1)
            return false;

        string entity = text.Substring(startIndex + 1, semi - startIndex - 1);
        consumed = semi - startIndex + 1;

        if (string.Equals(entity, "amp", StringComparison.OrdinalIgnoreCase))
        {
            decoded = '&';
            return true;
        }
        if (string.Equals(entity, "lt", StringComparison.OrdinalIgnoreCase))
        {
            decoded = '<';
            return true;
        }
        if (string.Equals(entity, "gt", StringComparison.OrdinalIgnoreCase))
        {
            decoded = '>';
            return true;
        }
        if (string.Equals(entity, "quot", StringComparison.OrdinalIgnoreCase))
        {
            decoded = '"';
            return true;
        }
        if (string.Equals(entity, "apos", StringComparison.OrdinalIgnoreCase))
        {
            decoded = '\'';
            return true;
        }
        if (string.Equals(entity, "nbsp", StringComparison.OrdinalIgnoreCase))
        {
            decoded = ' ';
            return true;
        }

        if (entity.Length >= 2 && entity[0] == '#')
        {
            int codePoint;
            bool parsed = (entity[1] == 'x' || entity[1] == 'X')
                ? int.TryParse(entity.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out codePoint)
                : int.TryParse(entity.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out codePoint);

            if (parsed && codePoint >= 0x20 && codePoint <= 0xFFFF)
            {
                decoded = (char)codePoint;
                return true;
            }
        }

        return false;
    }

    private string EvaluateHeadlessScript(string script)
    {
        string expr = NormalizeScriptExpression(script);
        if (expr.Length == 0 ||
            string.Equals(expr, "null", StringComparison.Ordinal) ||
            string.Equals(expr, "undefined", StringComparison.Ordinal) ||
            string.Equals(expr, "void 0", StringComparison.Ordinal))
        {
            return "null";
        }

        if (string.Equals(expr, "true", StringComparison.Ordinal))
            return "true";
        if (string.Equals(expr, "false", StringComparison.Ordinal))
            return "false";

        if (string.Equals(expr, "document.title", StringComparison.Ordinal))
            return JsonQuote(_documentTitle);

        if (string.Equals(expr, "window.location.href", StringComparison.Ordinal) ||
            string.Equals(expr, "location.href", StringComparison.Ordinal) ||
            string.Equals(expr, "document.location.href", StringComparison.Ordinal) ||
            string.Equals(expr, "document.URL", StringComparison.Ordinal))
        {
            return JsonQuote(_source != null ? _source.AbsoluteUri : "about:blank");
        }

        if (string.Equals(expr, "window.location.host", StringComparison.Ordinal) ||
            string.Equals(expr, "location.host", StringComparison.Ordinal))
        {
            return JsonQuote(_source != null ? _source.Authority : string.Empty);
        }

        if (string.Equals(expr, "window.location.hostname", StringComparison.Ordinal) ||
            string.Equals(expr, "location.hostname", StringComparison.Ordinal))
        {
            return JsonQuote(_source != null ? _source.Host : string.Empty);
        }

        if (string.Equals(expr, "window.location.pathname", StringComparison.Ordinal) ||
            string.Equals(expr, "location.pathname", StringComparison.Ordinal))
        {
            return JsonQuote(_source != null ? _source.AbsolutePath : string.Empty);
        }

        if (string.Equals(expr, "window.location.protocol", StringComparison.Ordinal) ||
            string.Equals(expr, "location.protocol", StringComparison.Ordinal))
        {
            return JsonQuote(_source != null ? _source.Scheme + ":" : "about:");
        }

        if (string.Equals(expr, "document.readyState", StringComparison.Ordinal))
            return IsLoading ? "\"loading\"" : "\"complete\"";

        if (string.Equals(expr, "document.body.innerText", StringComparison.Ordinal) ||
            string.Equals(expr, "document.body.textContent", StringComparison.Ordinal))
        {
            return JsonQuote(_cachedPlainTextPreview);
        }

        if (string.Equals(expr, "navigator.userAgent", StringComparison.Ordinal))
            return JsonQuote("MacUI.Sharp/0.8 (Headless)");

        if (string.Equals(expr, "window.devicePixelRatio", StringComparison.Ordinal))
            return "1";

        if (TryParseJsStringLiteral(expr, out string parsedString))
            return JsonQuote(parsedString);

        if (TryEvaluateArithmetic(expr, out double arithmeticResult))
            return FormatJsNumber(arithmeticResult);

        return "null";
    }

    private static string NormalizeScriptExpression(string script)
    {
        string expr = script.Trim();
        while (expr.Length > 0 && expr[expr.Length - 1] == ';')
            expr = expr.Substring(0, expr.Length - 1).TrimEnd();

        if (expr.StartsWith("return", StringComparison.Ordinal) &&
            expr.Length > 6 &&
            char.IsWhiteSpace(expr[6]))
        {
            expr = expr.Substring(6).Trim();
        }

        while (expr.Length >= 2 && expr[0] == '(' && expr[expr.Length - 1] == ')' && AreOuterParensBalanced(expr))
        {
            expr = expr.Substring(1, expr.Length - 2).Trim();
        }

        return expr;
    }

    private static bool AreOuterParensBalanced(string expr)
    {
        int depth = 0;
        for (int i = 0; i < expr.Length; i++)
        {
            char c = expr[i];
            if (c == '(')
                depth++;
            else if (c == ')')
            {
                depth--;
                if (depth == 0 && i < expr.Length - 1)
                    return false;
            }
        }

        return depth == 0;
    }

    private static bool TryParseJsStringLiteral(string expr, out string value)
    {
        value = string.Empty;
        if (expr.Length < 2)
            return false;

        char quote = expr[0];
        if ((quote != '"' && quote != '\'') || expr[expr.Length - 1] != quote)
            return false;

        var sb = new StringBuilder(expr.Length - 2);
        for (int i = 1; i < expr.Length - 1; i++)
        {
            char c = expr[i];
            if (c == '\\')
            {
                if (i + 1 >= expr.Length - 1)
                    return false;

                char esc = expr[++i];
                switch (esc)
                {
                    case '\\': sb.Append('\\'); break;
                    case '"': sb.Append('"'); break;
                    case '\'': sb.Append('\''); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    default: sb.Append(esc); break;
                }
            }
            else if (c == quote)
            {
                return false;
            }
            else
            {
                sb.Append(c);
            }
        }

        value = sb.ToString();
        return true;
    }

    private static bool TryEvaluateArithmetic(string expr, out double result)
    {
        int pos = 0;
        if (!TryParseAdditive(expr, ref pos, out result))
            return false;

        SkipSpaces(expr, ref pos);
        if (pos != expr.Length || double.IsNaN(result) || double.IsInfinity(result))
            return false;

        return true;
    }

    private static bool TryParseAdditive(string expr, ref int pos, out double value)
    {
        if (!TryParseMultiplicative(expr, ref pos, out value))
            return false;

        while (true)
        {
            SkipSpaces(expr, ref pos);
            if (pos >= expr.Length)
                break;

            char op = expr[pos];
            if (op != '+' && op != '-')
                break;

            pos++;
            if (!TryParseMultiplicative(expr, ref pos, out double rhs))
                return false;

            value = op == '+' ? value + rhs : value - rhs;
        }

        return true;
    }

    private static bool TryParseMultiplicative(string expr, ref int pos, out double value)
    {
        if (!TryParseUnary(expr, ref pos, out value))
            return false;

        while (true)
        {
            SkipSpaces(expr, ref pos);
            if (pos >= expr.Length)
                break;

            char op = expr[pos];
            if (op != '*' && op != '/')
                break;

            pos++;
            if (!TryParseUnary(expr, ref pos, out double rhs))
                return false;

            if (op == '/')
            {
                if (Math.Abs(rhs) < 1e-15d)
                    return false;
                value /= rhs;
            }
            else
            {
                value *= rhs;
            }
        }

        return true;
    }

    private static bool TryParseUnary(string expr, ref int pos, out double value)
    {
        SkipSpaces(expr, ref pos);
        if (pos < expr.Length && (expr[pos] == '+' || expr[pos] == '-'))
        {
            bool negative = expr[pos] == '-';
            pos++;
            if (!TryParseUnary(expr, ref pos, out value))
                return false;
            if (negative)
                value = -value;
            return true;
        }

        return TryParsePrimary(expr, ref pos, out value);
    }

    private static bool TryParsePrimary(string expr, ref int pos, out double value)
    {
        value = 0d;
        SkipSpaces(expr, ref pos);
        if (pos >= expr.Length)
            return false;

        if (expr[pos] == '(')
        {
            pos++;
            if (!TryParseAdditive(expr, ref pos, out value))
                return false;
            SkipSpaces(expr, ref pos);
            if (pos >= expr.Length || expr[pos] != ')')
                return false;
            pos++;
            return true;
        }

        int start = pos;
        bool hasDigit = false;
        bool hasDot = false;
        while (pos < expr.Length)
        {
            char c = expr[pos];
            if (c >= '0' && c <= '9')
            {
                hasDigit = true;
                pos++;
            }
            else if (c == '.' && !hasDot)
            {
                hasDot = true;
                pos++;
            }
            else
            {
                break;
            }
        }

        if (!hasDigit)
            return false;

        string token = expr.Substring(start, pos - start);
        return double.TryParse(token, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }

    private static void SkipSpaces(string expr, ref int pos)
    {
        while (pos < expr.Length && char.IsWhiteSpace(expr[pos]))
            pos++;
    }

    private static string FormatJsNumber(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return "null";

        if (Math.Abs(value) < 1e-12d)
            return "0";

        double rounded = Math.Round(value);
        if (Math.Abs(value - rounded) < 1e-9d && rounded >= long.MinValue && rounded <= long.MaxValue)
            return ((long)rounded).ToString(CultureInfo.InvariantCulture);

        return value.ToString("G15", CultureInfo.InvariantCulture);
    }

    private static string JsonQuote(string value)
    {
        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\r': sb.Append("\\r"); break;
                case '\n': sb.Append("\\n"); break;
                case '\t': sb.Append("\\t"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                default:
                    if (c < 0x20)
                    {
                        sb.Append("\\u");
                        sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(c);
                    }
                    break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }
}
