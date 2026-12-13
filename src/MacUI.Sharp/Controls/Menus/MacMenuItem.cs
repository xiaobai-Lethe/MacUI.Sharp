namespace MacUI.Sharp.Controls;

/// <summary>
/// Data model representing a command, toggleable option, separator, or nested submenu entry
/// hosted inside a <see cref="MacContextMenu"/> or <see cref="MacMenuBar"/>.
/// </summary>
public class MacMenuItem
{
    public MacMenuItem()
    {
    }

    public MacMenuItem(
        string title,
        Action? onClick = null,
        string? shortcutText = null,
        MacIconGlyph icon = MacIconGlyph.None,
        bool isChecked = false,
        bool isEnabled = true,
        bool isDestructive = false,
        string? id = null)
    {
        Title = title ?? string.Empty;
        Id = string.IsNullOrEmpty(id) ? Title : id!;
        OnClick = onClick;
        ShortcutText = shortcutText;
        Icon = icon;
        IsChecked = isChecked;
        IsEnabled = isEnabled;
        IsDestructive = isDestructive;
    }

    /// <summary>
    /// Optional logical identifier for this menu item.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Visible title label rendered in the menu row.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Optional SF Symbols-inspired leading icon glyph.
    /// </summary>
    public MacIconGlyph Icon { get; set; } = MacIconGlyph.None;

    /// <summary>
    /// Optional keyboard shortcut hint displayed trailing right (for example <c>"⌘C"</c>, <c>"⇧⌘S"</c>).
    /// </summary>
    public string? ShortcutText { get; set; }

    /// <summary>
    /// When <see langword="true"/>, displays a crisp macOS checkmark in the leading gutter.
    /// </summary>
    public bool IsChecked { get; set; }

    /// <summary>
    /// Controls whether the item is interactive and selectable. Defaults to <see langword="true"/>.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// When <see langword="true"/>, renders a subtle horizontal macOS menu separator hairline.
    /// </summary>
    public bool IsSeparator { get; set; }

    /// <summary>
    /// When <see langword="true"/>, styles the item in macOS System Red to indicate a destructive action.
    /// </summary>
    public bool IsDestructive { get; set; }

    /// <summary>
    /// Child menu items that open as a cascading submenu when hovered or activated.
    /// </summary>
    public List<MacMenuItem> SubItems { get; } = new();

    /// <summary>
    /// Optional callback invoked when the item is clicked or activated via keyboard.
    /// </summary>
    public Action? OnClick { get; set; }

    /// <summary>
    /// Optional caller-defined tag metadata.
    /// </summary>
    public object? Tag { get; set; }

    /// <summary>
    /// Returns <see langword="true"/> when this menu item owns one or more cascading child items.
    /// </summary>
    public bool HasSubItems => SubItems.Count > 0;

    /// <summary>
    /// Creates a non-interactive horizontal menu separator item.
    /// </summary>
    public static MacMenuItem Separator() =>
        new()
        {
            Id = "-",
            IsSeparator = true,
            IsEnabled = false
        };

    /// <summary>
    /// Creates an actionable command menu item.
    /// </summary>
    public static MacMenuItem Action(
        string title,
        Action? onClick = null,
        string? shortcutText = null,
        MacIconGlyph icon = MacIconGlyph.None,
        bool isDestructive = false,
        bool isChecked = false,
        bool isEnabled = true,
        string? id = null) =>
        new(
            title: title,
            onClick: onClick,
            shortcutText: shortcutText,
            icon: icon,
            isChecked: isChecked,
            isEnabled: isEnabled,
            isDestructive: isDestructive,
            id: id);

    /// <summary>
    /// Creates a submenu item containing nested <paramref name="subItems"/>.
    /// </summary>
    public static MacMenuItem Submenu(
        string title,
        IEnumerable<MacMenuItem> subItems,
        MacIconGlyph icon = MacIconGlyph.None,
        bool isEnabled = true,
        string? id = null)
    {
        if (subItems == null)
            throw new ArgumentNullException(nameof(subItems));

        var item = new MacMenuItem(
            title: title,
            onClick: null,
            shortcutText: null,
            icon: icon,
            isChecked: false,
            isEnabled: isEnabled,
            isDestructive: false,
            id: id);
        item.SubItems.AddRange(subItems);
        return item;
    }
}
