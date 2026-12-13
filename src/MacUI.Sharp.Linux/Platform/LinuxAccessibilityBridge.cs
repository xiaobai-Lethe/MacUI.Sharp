using System.Globalization;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Immutable AT-SPI2 structured projection of a <see cref="MacAccessibilityNode"/> for Linux screen readers
/// (Orca / AT-SPI2 D-Bus registry) and automated accessibility tree inspection.
/// </summary>
public sealed class AtSpiAccessibleNode
{
    public AtSpiAccessibleNode(
        int runtimeId,
        string objectPath,
        string name,
        string atSpiRole,
        MacAccessibilityRole sourceRole,
        MacRect bounds,
        string? value,
        string? description,
        IReadOnlyList<string> states,
        IReadOnlyList<AtSpiAccessibleNode> children)
    {
        RuntimeId = runtimeId;
        ObjectPath = objectPath ?? string.Empty;
        Name = name ?? string.Empty;
        AtSpiRole = atSpiRole ?? "unknown";
        SourceRole = sourceRole;
        Bounds = bounds;
        Value = value;
        Description = description;
        States = states ?? Array.Empty<string>();
        Children = children ?? Array.Empty<AtSpiAccessibleNode>();
    }

    public int RuntimeId { get; }
    public string ObjectPath { get; }
    public string Name { get; }
    public string AtSpiRole { get; }
    public MacAccessibilityRole SourceRole { get; }
    public MacRect Bounds { get; }
    public string? Value { get; }
    public string? Description { get; }
    public IReadOnlyList<string> States { get; }
    public IReadOnlyList<AtSpiAccessibleNode> Children { get; }
}

/// <summary>
/// Linux AT-SPI2 accessibility bridge translating <see cref="IMacAccessibilityProvider"/> snapshots
/// into AT-SPI2 roles, state sets, D-Bus object paths, and structured diagnostic summaries.
/// </summary>
public sealed class LinuxAccessibilityBridge
{
    public const string DefaultObjectPathPrefix = "/org/a11y/atspi/accessible";

    private readonly IntPtr _windowHandle;
    private IMacAccessibilityProvider? _provider;

    public LinuxAccessibilityBridge(IntPtr windowHandle = default)
    {
        _windowHandle = windowHandle;
    }

    /// <summary>
    /// Gets the native Linux window handle associated with this accessibility bridge.
    /// </summary>
    public IntPtr WindowHandle => _windowHandle;

    /// <summary>
    /// Gets or sets the live <see cref="IMacAccessibilityProvider"/> exposed to AT-SPI2 consumers.
    /// </summary>
    public IMacAccessibilityProvider? Provider
    {
        get => _provider;
        set => _provider = value;
    }

    /// <summary>
    /// Gets a value indicating whether an AT-SPI2 or D-Bus session bus address is present in the Linux environment.
    /// </summary>
    public static bool IsAtSpiBusAvailable
    {
        get
        {
            if (!PlatformInfo.IsLinux)
                return false;

            string? atSpiBus = Environment.GetEnvironmentVariable("AT_SPI_BUS_ADDRESS");
            if (!string.IsNullOrWhiteSpace(atSpiBus))
                return true;

            string? dbusAddr = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
            return !string.IsNullOrWhiteSpace(dbusAddr);
        }
    }

    /// <summary>
    /// Builds a structured AT-SPI2 snapshot of the currently attached <see cref="Provider"/>.
    /// </summary>
    public AtSpiAccessibleNode? BuildSnapshot() => ProjectTree(_provider);

    /// <summary>
    /// Hit-tests the attached <see cref="Provider"/> at the given DIP coordinate and projects the matched node.
    /// </summary>
    public AtSpiAccessibleNode? HitTest(MacPoint dipPoint)
    {
        IMacAccessibilityProvider? provider = _provider;
        if (provider == null)
            return null;

        MacAccessibilityNode? node = provider.HitTestAccessibilityNode(dipPoint);
        return node != null ? ProjectNode(node) : null;
    }

    /// <summary>
    /// Queries the currently focused node from the attached <see cref="Provider"/> and projects it into AT-SPI2 format.
    /// </summary>
    public AtSpiAccessibleNode? GetFocusedNode()
    {
        IMacAccessibilityProvider? provider = _provider;
        if (provider == null)
            return null;

        MacAccessibilityNode? node = provider.GetFocusedAccessibilityNode();
        return node != null ? ProjectNode(node) : null;
    }

    /// <summary>
    /// Exports a structured AT-SPI2 tree summary for the currently attached <see cref="Provider"/>.
    /// </summary>
    public string ExportSummary() => ExportAtSpiTreeSummary(_provider);

    /// <summary>
    /// Maps a <see cref="MacAccessibilityRole"/> to its canonical AT-SPI2 role name.
    /// </summary>
    public static string MapAtSpiRole(MacAccessibilityRole role) => role switch
    {
        MacAccessibilityRole.Window => "frame",
        MacAccessibilityRole.Pane => "panel",
        MacAccessibilityRole.Button => "push-button",
        MacAccessibilityRole.CheckBox => "check-box",
        MacAccessibilityRole.RadioButton => "radio-button",
        MacAccessibilityRole.ToggleSwitch => "toggle-button",
        MacAccessibilityRole.TextBox => "text",
        MacAccessibilityRole.Text => "label",
        MacAccessibilityRole.Slider => "slider",
        MacAccessibilityRole.ProgressBar => "progress-bar",
        MacAccessibilityRole.List => "list",
        MacAccessibilityRole.ListItem => "list-item",
        MacAccessibilityRole.Tree => "tree",
        MacAccessibilityRole.TreeItem => "tree-item",
        MacAccessibilityRole.Tab => "page-tab-list",
        MacAccessibilityRole.TabItem => "page-tab",
        MacAccessibilityRole.Menu => "menu",
        MacAccessibilityRole.MenuItem => "menu-item",
        MacAccessibilityRole.ComboBox => "combo-box",
        MacAccessibilityRole.Dialog => "dialog",
        MacAccessibilityRole.ScrollBar => "scroll-bar",
        MacAccessibilityRole.Toolbar => "tool-bar",
        MacAccessibilityRole.Group => "grouping",
        MacAccessibilityRole.Image => "image",
        MacAccessibilityRole.Link => "link",
        _ => "unknown"
    };

    /// <summary>
    /// Computes the AT-SPI2 state set strings for a <see cref="MacAccessibilityNode"/>.
    /// </summary>
    public static IReadOnlyList<string> BuildAtSpiStates(MacAccessibilityNode node)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));

        var states = new List<string>(8)
        {
            "visible",
            "showing"
        };

        if (node.IsEnabled)
        {
            states.Add("enabled");
            states.Add("sensitive");
        }

        if (node.IsFocusable)
            states.Add("focusable");

        if (node.IsFocused)
            states.Add("focused");

        if (node.IsChecked.HasValue)
        {
            states.Add("checkable");
            if (node.IsChecked.Value)
                states.Add("checked");
        }

        return states;
    }

    /// <summary>
    /// Recursively projects a <see cref="MacAccessibilityNode"/> into an <see cref="AtSpiAccessibleNode"/>.
    /// </summary>
    public static AtSpiAccessibleNode ProjectNode(
        MacAccessibilityNode node,
        string objectPathPrefix = DefaultObjectPathPrefix)
    {
        if (node == null)
            throw new ArgumentNullException(nameof(node));

        string safePrefix = string.IsNullOrWhiteSpace(objectPathPrefix)
            ? DefaultObjectPathPrefix
            : objectPathPrefix.TrimEnd('/');

        string objectPath = string.Format(
            CultureInfo.InvariantCulture,
            "{0}/{1}",
            safePrefix,
            node.RuntimeId);

        IReadOnlyList<MacAccessibilityNode> sourceChildren = node.Children;
        AtSpiAccessibleNode[] projectedChildren;
        if (sourceChildren.Count == 0)
        {
            projectedChildren = Array.Empty<AtSpiAccessibleNode>();
        }
        else
        {
            projectedChildren = new AtSpiAccessibleNode[sourceChildren.Count];
            for (int i = 0; i < sourceChildren.Count; i++)
                projectedChildren[i] = ProjectNode(sourceChildren[i], safePrefix);
        }

        return new AtSpiAccessibleNode(
            node.RuntimeId,
            objectPath,
            node.Name,
            MapAtSpiRole(node.Role),
            node.Role,
            node.Bounds,
            node.Value,
            node.HelpText,
            BuildAtSpiStates(node),
            projectedChildren);
    }

    /// <summary>
    /// Projects the full accessibility tree exposed by <paramref name="provider"/> into AT-SPI2 nodes.
    /// </summary>
    public static AtSpiAccessibleNode? ProjectTree(IMacAccessibilityProvider? provider)
    {
        if (provider == null)
            return null;

        MacAccessibilityNode? root = provider.BuildAccessibilityTree();
        return root != null ? ProjectNode(root) : null;
    }

    /// <summary>
    /// Exports a deterministic, human- and machine-readable AT-SPI2 tree summary string for Linux
    /// screen-reader diagnostics and automated accessibility verification.
    /// </summary>
    public static string ExportAtSpiTreeSummary(IMacAccessibilityProvider? provider)
    {
        AtSpiAccessibleNode? root = ProjectTree(provider);
        if (root == null)
            return string.Empty;

        var sb = new StringBuilder();
        AppendNodeSummary(sb, root, depth: 0);
        return sb.ToString();
    }

    private static void AppendNodeSummary(StringBuilder sb, AtSpiAccessibleNode node, int depth)
    {
        if (sb.Length > 0)
            sb.Append('\n');

        sb.Append(' ', depth * 2);
        sb.Append('[');
        sb.Append(node.AtSpiRole);
        sb.Append("] \"");
        sb.Append(EscapeQuoted(node.Name));
        sb.Append("\" id=");
        sb.Append(node.RuntimeId.ToString(CultureInfo.InvariantCulture));
        sb.Append(" path=");
        sb.Append(node.ObjectPath);
        sb.Append(string.Format(
            CultureInfo.InvariantCulture,
            " bounds=({0:0.##},{1:0.##},{2:0.##},{3:0.##})",
            node.Bounds.X,
            node.Bounds.Y,
            node.Bounds.Width,
            node.Bounds.Height));

        if (node.States.Count > 0)
        {
            sb.Append(" states=[");
            for (int i = 0; i < node.States.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(node.States[i]);
            }
            sb.Append(']');
        }

        if (!string.IsNullOrEmpty(node.Value))
        {
            sb.Append(" value=\"");
            sb.Append(EscapeQuoted(node.Value!));
            sb.Append('"');
        }

        if (!string.IsNullOrEmpty(node.Description))
        {
            sb.Append(" desc=\"");
            sb.Append(EscapeQuoted(node.Description!));
            sb.Append('"');
        }

        for (int i = 0; i < node.Children.Count; i++)
            AppendNodeSummary(sb, node.Children[i], depth + 1);
    }

    private static string EscapeQuoted(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        return text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
    }
}
