using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
#if NET8_0_OR_GREATER
using System.Text.Encodings.Web;
using System.Text.Json;
#endif
using MacNotes.Models;
using MacUI.Sharp.Controls;

namespace MacNotes.Services;

/// <summary>
/// Manages MacNotes folders, Markdown notes, search/querying, Trash lifecycle,
/// and reflection-free JSON persistence across .NET Framework 4.8 and .NET 8–11.
/// </summary>
public sealed class NoteStore
{
    /// <summary>
    /// Built-in smart folder identifier displaying all non-deleted notes.
    /// </summary>
    public const string AllFolderId = "all";

    /// <summary>
    /// Built-in smart folder identifier displaying all pinned non-deleted notes.
    /// </summary>
    public const string PinnedFolderId = "pinned";

    /// <summary>
    /// Built-in content folder identifier for engineering notes.
    /// </summary>
    public const string EngineeringFolderId = "engineering";

    /// <summary>
    /// Built-in content folder identifier for design and product ideas.
    /// </summary>
    public const string IdeasFolderId = "ideas";

    /// <summary>
    /// Built-in system folder identifier displaying soft-deleted notes.
    /// </summary>
    public const string TrashFolderId = "trash";

    private const int CurrentSchemaVersion = 1;
    private const int MaxJsonDepth = 32;

    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly List<NoteFolder> _folders;
    private readonly ReadOnlyCollection<NoteFolder> _readonlyFolders;
    private readonly List<NoteDocument> _notes;
    private readonly ReadOnlyCollection<NoteDocument> _readonlyNotes;

    /// <summary>
    /// Initializes an empty <see cref="NoteStore"/> pre-populated with the standard MacNotes folders.
    /// </summary>
    public NoteStore()
    {
        _folders = CreateDefaultFolders();
        _readonlyFolders = new ReadOnlyCollection<NoteFolder>(_folders);
        _notes = new List<NoteDocument>();
        _readonlyNotes = new ReadOnlyCollection<NoteDocument>(_notes);
    }

    /// <summary>
    /// Gets the read-only list of folders in this store.
    /// </summary>
    public IReadOnlyList<NoteFolder> Folders => _readonlyFolders;

    /// <summary>
    /// Gets the read-only list of all notes in this store (including notes in Trash).
    /// </summary>
    public IReadOnlyList<NoteDocument> Notes => _readonlyNotes;

    /// <summary>
    /// Gets a value indicating whether there are in-memory changes that have not been persisted to disk.
    /// </summary>
    public bool HasUnsavedChanges { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp of the most recent successful save or loaded snapshot, if any.
    /// </summary>
    public DateTime? LastSavedUtc { get; private set; }

    /// <summary>
    /// Gets or sets the target JSON file path used by <see cref="FlushAutoSave"/>.
    /// </summary>
    public string? AutoSavePath { get; set; }

    /// <summary>
    /// Raised whenever notes, folders, or dirty state change.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Raised after <see cref="SaveToFile"/> or <see cref="FlushAutoSave"/> persists the store successfully.
    /// </summary>
    public event Action<string?>? Saved;

    /// <summary>
    /// Creates a new <see cref="NoteStore"/> pre-seeded with four rich, realistic Markdown sample notes
    /// covering headings, checklists, tags, pinned items, bilingual typography, and C# code blocks.
    /// </summary>
    public static NoteStore CreateSampleStore()
    {
        var store = new NoteStore();

        store._notes.Add(new NoteDocument
        {
            Id = "sample-release-v09",
            FolderId = EngineeringFolderId,
            Title = "MacUI.Sharp V1.0-BETA Architecture & Release Notes",
            MarkdownBody =
                "# MacUI.Sharp V1.0-BETA Architecture & Release Notes\n\n" +
                "Cross-platform macOS Sequoia & Liquid Glass desktop UI framework for Windows (Win32) and Linux (X11 + Native Wayland) targeting .NET 4.8 and .NET 8–11.\n\n" +
                "## Release Verification Checklist\n" +
                "- [x] Zero-reflection NativeAOT & Trimming compatibility across all core libraries\n" +
                "- [x] HiDPI ClearType & Skia 渲染API retained GPU offscreen compositing\n" +
                "- [x] Complete bilingual English & Simplified Chinese live switching\n" +
                "- [ ] Publish V1.0-BETA NuGet packages and showcase sample apps\n\n" +
                "## Quick Desktop Bootstrap\n" +
                "```csharp\n" +
                "using MacUI.Sharp.Desktop;\n" +
                "using MacUI.Sharp.Theme;\n\n" +
                "var app = MacDesktopApp.Create()\n" +
                "    .WithTitle(\"MacNotes — V1.0-BETA\")\n" +
                "    .WithTheme(MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue));\n\n" +
                "app.Run();\n" +
                "```\n\n" +
                "> Tip: Keep persistence layers reflection-free so `PublishAot=true` produces fast, self-contained native executables.",
            Tags = new List<string> { "release", "architecture", "nativeaot", "net10" },
            IsPinned = true,
            IsDeleted = false,
            CreatedUtc = new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc),
            UpdatedUtc = new DateTime(2026, 12, 15, 1, 20, 0, DateTimeKind.Utc)
        });

        store._notes.Add(new NoteDocument
        {
            Id = "sample-liquid-glass",
            FolderId = IdeasFolderId,
            Title = "Liquid Glass & Sequoia Visual Polish",
            MarkdownBody =
                "# Liquid Glass & Sequoia Visual Polish\n\n" +
                "采用液态玻璃材质与清晰高分屏渲染API，兼顾经典 Sequoia 质感与深浅双主题的层次对比。\n\n" +
                "## Typography & Material Checklist\n" +
                "- [x] Balanced translucent sidebar vibrancy with crisp hairline dividers\n" +
                "- [x] Unified SF Symbols-inspired geometric vector icons via `MacIconGlyph`\n" +
                "- [x] Consistent light & dark focus rings on editor surfaces\n" +
                "- [ ] Add subtle spring transition when pinning or archiving notes\n\n" +
                "## Design Principles\n" +
                "- Prioritize content legibility: generous padding, calm secondary metadata, and sharp code blocks.\n" +
                "- Keep bilingual labels concise so Chinese and English layouts stay aligned without clipping.\n\n" +
                "> Simplicity is about subtracting the obvious and adding the meaningful.",
            Tags = new List<string> { "design", "liquid-glass", "typography", "bilingual" },
            IsPinned = true,
            IsDeleted = false,
            CreatedUtc = new DateTime(2026, 12, 11, 14, 30, 0, DateTimeKind.Utc),
            UpdatedUtc = new DateTime(2026, 12, 14, 18, 45, 0, DateTimeKind.Utc)
        });

        store._notes.Add(new NoteDocument
        {
            Id = "sample-skia-rendering",
            FolderId = EngineeringFolderId,
            Title = "Skia Retained GPU Layer & Idle Power Notes",
            MarkdownBody =
                "# Skia Retained GPU Layer & Idle Power Notes\n\n" +
                "Multi-buffered GPU swap chains (WGL, ANGLE EGL, GLX, Vulkan, Wayland EGL) require a retained GPU offscreen surface before partial dirty-rect clipping can be enabled safely.\n\n" +
                "## Frame Scheduling Checklist\n" +
                "- [x] Zero-wakeup idle event loop when no animations or timers are active\n" +
                "- [x] Single `SKBlendMode.Src` blit from retained offscreen layer to swap chain\n" +
                "- [x] Lock-free canonical 24x24 vector path caching in `MacGlyphPaths`\n" +
                "- [ ] Benchmark 4K 144Hz scrolling throughput under Linux Wayland\n\n" +
                "## Atomic Store Auto-Save Snippet\n" +
                "```csharp\n" +
                "store.AutoSavePath = Path.Combine(appDataDir, \"macnotes.json\");\n" +
                "if (store.HasUnsavedChanges)\n" +
                "{\n" +
                "    store.FlushAutoSave();\n" +
                "}\n" +
                "```",
            Tags = new List<string> { "skia", "performance", "hidpi", "rendering" },
            IsPinned = false,
            IsDeleted = false,
            CreatedUtc = new DateTime(2026, 12, 12, 11, 15, 0, DateTimeKind.Utc),
            UpdatedUtc = new DateTime(2026, 12, 14, 16, 10, 0, DateTimeKind.Utc)
        });

        store._notes.Add(new NoteDocument
        {
            Id = "sample-shortcuts-workflow",
            FolderId = IdeasFolderId,
            Title = "MacNotes Keyboard Shortcuts & Daily Workflow",
            MarkdownBody =
                "# MacNotes Keyboard Shortcuts & Daily Workflow\n\n" +
                "Capture ideas quickly with full-text search across titles, Markdown content, and tags, backed by safe Trash recovery and automatic JSON snapshots.\n\n" +
                "## Everyday Shortcuts\n" +
                "- `Ctrl+N` — Create a new Markdown note in the current folder\n" +
                "- `Ctrl+S` — Flush changes immediately to disk\n" +
                "- `Ctrl+F` — Jump to instant title, body, and tag search\n" +
                "- `Ctrl+K` — Open the Command Palette for quick folder navigation\n\n" +
                "## Weekly Review Checklist\n" +
                "- [x] Pin active sprint specifications to the top of the list\n" +
                "- [x] Tag engineering architecture notes for rapid recall\n" +
                "- [ ] Empty Trash after verifying archived drafts are no longer needed",
            Tags = new List<string> { "workflow", "shortcuts", "markdown", "productivity" },
            IsPinned = false,
            IsDeleted = false,
            CreatedUtc = new DateTime(2026, 12, 13, 8, 0, 0, DateTimeKind.Utc),
            UpdatedUtc = new DateTime(2026, 12, 14, 9, 30, 0, DateTimeKind.Utc)
        });

        store.HasUnsavedChanges = false;
        return store;
    }

    /// <summary>
    /// Creates and adds a new <see cref="NoteDocument"/> in the specified folder, marks the store dirty,
    /// and raises <see cref="Changed"/>.
    /// </summary>
    public NoteDocument CreateNote(
        string folderId = EngineeringFolderId,
        string? title = null,
        string? markdownBody = null)
    {
        bool pinNewNote = string.Equals(folderId, PinnedFolderId, StringComparison.OrdinalIgnoreCase);
        string resolvedFolderId = NormalizeContentFolderId(folderId);
        string resolvedTitle = string.IsNullOrWhiteSpace(title) ? "Untitled Note" : title!.Trim();
        string resolvedBody = markdownBody ?? ("# " + resolvedTitle + "\n\n");
        DateTime now = DateTime.UtcNow;

        var note = new NoteDocument
        {
            Id = Guid.NewGuid().ToString("N"),
            FolderId = resolvedFolderId,
            Title = resolvedTitle,
            MarkdownBody = resolvedBody,
            Tags = new List<string>(),
            IsPinned = pinNewNote,
            IsDeleted = false,
            CreatedUtc = now,
            UpdatedUtc = now
        };

        _notes.Add(note);
        MarkDirty();
        return note;
    }

    /// <summary>
    /// Deletes a note by ID. By default moves the note to Trash (<see cref="NoteDocument.IsDeleted"/> = <see langword="true"/>);
    /// when <paramref name="permanent"/> is <see langword="true"/>, removes the note completely from the store.
    /// </summary>
    public bool DeleteNote(string noteId, bool permanent = false)
    {
        int index = FindIndexById(noteId);
        if (index < 0)
            return false;

        NoteDocument note = _notes[index];
        if (permanent)
        {
            _notes.RemoveAt(index);
            MarkDirty();
            return true;
        }

        if (note.IsDeleted)
            return false;

        note.IsDeleted = true;
        note.UpdatedUtc = DateTime.UtcNow;
        MarkDirty();
        return true;
    }

    /// <summary>
    /// Restores a soft-deleted note from Trash back to its content folder.
    /// </summary>
    public bool RestoreNote(string noteId)
    {
        NoteDocument? note = FindById(noteId);
        if (note == null || !note.IsDeleted)
            return false;

        note.IsDeleted = false;
        note.FolderId = NormalizeContentFolderId(note.FolderId);
        note.UpdatedUtc = DateTime.UtcNow;
        MarkDirty();
        return true;
    }

    /// <summary>
    /// Moves an existing note to the specified target folder. Moving a note to <see cref="TrashFolderId"/>
    /// soft-deletes it; virtual folders (<see cref="AllFolderId"/>, <see cref="PinnedFolderId"/>) are rejected.
    /// </summary>
    public bool MoveNoteToFolder(string noteId, string folderId)
    {
        if (string.IsNullOrWhiteSpace(folderId))
            return false;

        NoteDocument? note = FindById(noteId);
        if (note == null)
            return false;

        string trimmedFolderId = folderId.Trim();

        if (string.Equals(trimmedFolderId, TrashFolderId, StringComparison.OrdinalIgnoreCase))
            return DeleteNote(noteId, permanent: false);

        if (string.Equals(trimmedFolderId, AllFolderId, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmedFolderId, PinnedFolderId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string canonicalFolderId = ResolveCanonicalFolderId(trimmedFolderId);
        if (!note.IsDeleted && string.Equals(note.FolderId, canonicalFolderId, StringComparison.OrdinalIgnoreCase))
            return false;

        note.FolderId = canonicalFolderId;
        note.IsDeleted = false;
        note.UpdatedUtc = DateTime.UtcNow;
        MarkDirty();
        return true;
    }

    /// <summary>
    /// Toggles the pinned status of an active (non-deleted) note.
    /// </summary>
    public bool TogglePin(string noteId)
    {
        NoteDocument? note = FindById(noteId);
        if (note == null || note.IsDeleted)
            return false;

        note.IsPinned = !note.IsPinned;
        note.UpdatedUtc = DateTime.UtcNow;
        MarkDirty();
        return true;
    }

    /// <summary>
    /// Finds a note by its unique identifier, or returns <see langword="null"/> if not found.
    /// </summary>
    public NoteDocument? FindById(string? noteId)
    {
        int index = FindIndexById(noteId);
        return index >= 0 ? _notes[index] : null;
    }

    /// <summary>
    /// Counts the number of notes belonging to the specified folder or smart collection.
    /// </summary>
    public int CountNotesInFolder(string folderId)
    {
        if (string.IsNullOrWhiteSpace(folderId))
            return 0;

        int count = 0;
        for (int i = 0; i < _notes.Count; i++)
        {
            if (MatchesFolder(_notes[i], folderId))
                count++;
        }

        return count;
    }

    /// <summary>
    /// Queries notes matching the specified folder and optional case-insensitive search query
    /// (matching <see cref="NoteDocument.Title"/>, <see cref="NoteDocument.MarkdownBody"/>, and
    /// <see cref="NoteDocument.Tags"/>), ordered with pinned notes first and newest
    /// <see cref="NoteDocument.UpdatedUtc"/> descending.
    /// </summary>
    public IReadOnlyList<NoteDocument> QueryNotes(string folderId, string? searchQuery = null)
    {
        var results = new List<NoteDocument>();
        if (string.IsNullOrWhiteSpace(folderId))
            return results;

        string? term = string.IsNullOrWhiteSpace(searchQuery) ? null : searchQuery!.Trim();

        for (int i = 0; i < _notes.Count; i++)
        {
            NoteDocument note = _notes[i];
            if (!MatchesFolder(note, folderId))
                continue;

            if (term != null && !MatchesSearch(note, term))
                continue;

            results.Add(note);
        }

        results.Sort(CompareNotesForDisplay);
        return results;
    }

    /// <summary>
    /// Marks the store as having unsaved changes and raises <see cref="Changed"/>.
    /// </summary>
    public void MarkDirty()
    {
        HasUnsavedChanges = true;
        Changed?.Invoke();
    }

    /// <summary>
    /// Serializes the current folders and notes to a formatted RFC 8259 JSON string without using reflection.
    /// </summary>
    public string SaveToJson()
    {
        DateTime timestamp = LastSavedUtc.HasValue ? NormalizeUtc(LastSavedUtc.Value) : DateTime.UtcNow;

#if NET8_0_OR_GREATER
        using var stream = new MemoryStream(2048);
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Indented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", CurrentSchemaVersion);
            writer.WriteString("savedUtc", FormatUtcIso8601(timestamp));

            writer.WriteStartArray("folders");
            for (int i = 0; i < _folders.Count; i++)
            {
                NoteFolder folder = _folders[i];
                writer.WriteStartObject();
                writer.WriteString("id", folder.Id ?? string.Empty);
                writer.WriteString("name", folder.Name ?? string.Empty);
                writer.WriteString("chineseName", folder.ChineseName ?? string.Empty);
                writer.WriteNumber("icon", (int)folder.Icon);
                writer.WriteBoolean("isSystem", folder.IsSystem);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteStartArray("notes");
            for (int i = 0; i < _notes.Count; i++)
            {
                NoteDocument note = _notes[i];
                writer.WriteStartObject();
                writer.WriteString("id", note.Id ?? string.Empty);
                writer.WriteString("folderId", string.IsNullOrEmpty(note.FolderId) ? EngineeringFolderId : note.FolderId);
                writer.WriteString("title", note.Title ?? string.Empty);
                writer.WriteString("markdownBody", note.MarkdownBody ?? string.Empty);

                writer.WriteStartArray("tags");
                if (note.Tags != null)
                {
                    for (int t = 0; t < note.Tags.Count; t++)
                        writer.WriteStringValue(note.Tags[t] ?? string.Empty);
                }
                writer.WriteEndArray();

                writer.WriteBoolean("isPinned", note.IsPinned);
                writer.WriteBoolean("isDeleted", note.IsDeleted);
                writer.WriteString("createdUtc", FormatUtcIso8601(NormalizeUtc(note.CreatedUtc)));
                writer.WriteString("updatedUtc", FormatUtcIso8601(NormalizeUtc(note.UpdatedUtc)));
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
#else
        var sb = new StringBuilder(2048);
        sb.Append("{\n");
        sb.Append("  \"version\": ").Append(CurrentSchemaVersion).Append(",\n");
        sb.Append("  \"savedUtc\": ");
        AppendJsonString(sb, FormatUtcIso8601(timestamp));
        sb.Append(",\n");

        sb.Append("  \"folders\": [");
        if (_folders.Count > 0)
            sb.Append('\n');

        for (int i = 0; i < _folders.Count; i++)
        {
            NoteFolder folder = _folders[i];
            sb.Append("    {\n");
            sb.Append("      \"id\": ");
            AppendJsonString(sb, folder.Id);
            sb.Append(",\n      \"name\": ");
            AppendJsonString(sb, folder.Name);
            sb.Append(",\n      \"chineseName\": ");
            AppendJsonString(sb, folder.ChineseName);
            sb.Append(",\n      \"icon\": ").Append((int)folder.Icon);
            sb.Append(",\n      \"isSystem\": ").Append(folder.IsSystem ? "true" : "false");
            sb.Append("\n    }");
            if (i + 1 < _folders.Count)
                sb.Append(',');
            sb.Append('\n');
        }

        if (_folders.Count > 0)
            sb.Append("  ");
        sb.Append("],\n");

        sb.Append("  \"notes\": [");
        if (_notes.Count > 0)
            sb.Append('\n');

        for (int i = 0; i < _notes.Count; i++)
        {
            NoteDocument note = _notes[i];
            sb.Append("    {\n");
            sb.Append("      \"id\": ");
            AppendJsonString(sb, note.Id);
            sb.Append(",\n      \"folderId\": ");
            AppendJsonString(sb, string.IsNullOrEmpty(note.FolderId) ? EngineeringFolderId : note.FolderId);
            sb.Append(",\n      \"title\": ");
            AppendJsonString(sb, note.Title);
            sb.Append(",\n      \"markdownBody\": ");
            AppendJsonString(sb, note.MarkdownBody);
            sb.Append(",\n      \"tags\": [");

            List<string>? tags = note.Tags;
            if (tags != null && tags.Count > 0)
            {
                sb.Append('\n');
                for (int t = 0; t < tags.Count; t++)
                {
                    sb.Append("        ");
                    AppendJsonString(sb, tags[t]);
                    if (t + 1 < tags.Count)
                        sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append("      ");
            }

            sb.Append("],\n      \"isPinned\": ").Append(note.IsPinned ? "true" : "false");
            sb.Append(",\n      \"isDeleted\": ").Append(note.IsDeleted ? "true" : "false");
            sb.Append(",\n      \"createdUtc\": ");
            AppendJsonString(sb, FormatUtcIso8601(NormalizeUtc(note.CreatedUtc)));
            sb.Append(",\n      \"updatedUtc\": ");
            AppendJsonString(sb, FormatUtcIso8601(NormalizeUtc(note.UpdatedUtc)));
            sb.Append("\n    }");
            if (i + 1 < _notes.Count)
                sb.Append(',');
            sb.Append('\n');
        }

        if (_notes.Count > 0)
            sb.Append("  ");
        sb.Append("]\n}");
        return sb.ToString();
#endif
    }

    /// <summary>
    /// Loads folders and notes from a reflection-free RFC 8259 JSON snapshot.
    /// Returns <see langword="false"/> without throwing or modifying existing state when
    /// <paramref name="json"/> is null, empty, or malformed.
    /// </summary>
    public bool LoadFromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return false;

        string source = json!;
        string normalizedJson = source[0] == '\uFEFF' ? source.Substring(1) : source;
        if (string.IsNullOrWhiteSpace(normalizedJson))
            return false;

        if (!TryParseStoreJson(normalizedJson, out ParsedStoreData parsed) || !parsed.HasNotes)
            return false;

        CommitParsedData(parsed);
        return true;
    }

    /// <summary>
    /// Persists the current store as UTF-8 JSON to <paramref name="filePath"/> using an atomic write-and-replace sequence.
    /// Returns <see langword="false"/> gracefully on invalid paths or I/O errors without throwing.
    /// </summary>
    public bool SaveToFile(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return false;

        string? tempPath = null;
        try
        {
            string fullPath = Path.GetFullPath(filePath!);
            string? directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory!);

            string json = SaveToJson();
            tempPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tempPath, json, Utf8NoBom);

#if NET8_0_OR_GREATER
            File.Move(tempPath, fullPath, overwrite: true);
#else
            if (File.Exists(fullPath))
            {
                try
                {
                    File.Replace(tempPath, fullPath, null);
                }
                catch (IOException)
                {
                    File.Copy(tempPath, fullPath, overwrite: true);
                    File.Delete(tempPath);
                }
            }
            else
            {
                File.Move(tempPath, fullPath);
            }
#endif
            tempPath = null;
            HasUnsavedChanges = false;
            LastSavedUtc = DateTime.UtcNow;
            Saved?.Invoke(filePath);
            return true;
        }
        catch (Exception ex) when (IsHandledFileException(ex))
        {
            return false;
        }
        finally
        {
            if (tempPath != null)
            {
                try
                {
                    if (File.Exists(tempPath))
                        File.Delete(tempPath);
                }
                catch
                {
                    // Best-effort temporary file cleanup.
                }
            }
        }
    }

    /// <summary>
    /// Loads a UTF-8 JSON note store snapshot from <paramref name="filePath"/>.
    /// Returns <see langword="false"/> gracefully if the file is missing, unreadable, or malformed
    /// without throwing or corrupting existing state.
    /// </summary>
    public bool LoadFromFile(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return false;

        try
        {
            if (!File.Exists(filePath!))
                return false;

            string json = File.ReadAllText(filePath!, Encoding.UTF8);
            if (!LoadFromJson(json))
                return false;

            if (!LastSavedUtc.HasValue)
            {
                try
                {
                    LastSavedUtc = File.GetLastWriteTimeUtc(filePath!);
                }
                catch
                {
                    // Optional metadata lookup.
                }
            }

            return true;
        }
        catch (Exception ex) when (IsHandledFileException(ex))
        {
            return false;
        }
    }

    /// <summary>
    /// Persists the store to <see cref="AutoSavePath"/> when <see cref="HasUnsavedChanges"/> is
    /// <see langword="true"/> and <see cref="AutoSavePath"/> is configured.
    /// </summary>
    public bool FlushAutoSave()
    {
        if (!HasUnsavedChanges || string.IsNullOrWhiteSpace(AutoSavePath))
            return false;

        return SaveToFile(AutoSavePath!);
    }

    private void CommitParsedData(ParsedStoreData parsed)
    {
        List<NoteFolder> mergedFolders = CreateDefaultFolders();
        var knownFolderIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < mergedFolders.Count; i++)
            knownFolderIds.Add(mergedFolders[i].Id);

        for (int i = 0; i < parsed.Folders.Count; i++)
        {
            NoteFolder candidate = parsed.Folders[i];
            if (string.IsNullOrWhiteSpace(candidate.Id))
                continue;

            string trimmedId = candidate.Id.Trim();
            if (knownFolderIds.Add(trimmedId))
            {
                mergedFolders.Add(new NoteFolder
                {
                    Id = trimmedId,
                    Name = string.IsNullOrWhiteSpace(candidate.Name) ? trimmedId : candidate.Name,
                    ChineseName = string.IsNullOrWhiteSpace(candidate.ChineseName)
                        ? (string.IsNullOrWhiteSpace(candidate.Name) ? trimmedId : candidate.Name)
                        : candidate.ChineseName,
                    Icon = candidate.Icon,
                    IsSystem = candidate.IsSystem
                });
            }
        }

        var normalizedNotes = new List<NoteDocument>(parsed.Notes.Count);
        var seenNoteIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < parsed.Notes.Count; i++)
        {
            NoteDocument note = parsed.Notes[i];
            string noteId = string.IsNullOrWhiteSpace(note.Id) ? Guid.NewGuid().ToString("N") : note.Id.Trim();
            while (!seenNoteIds.Add(noteId))
                noteId = Guid.NewGuid().ToString("N");

            note.Id = noteId;
            note.FolderId = NormalizeContentFolderId(note.FolderId, mergedFolders);
            note.Title = note.Title ?? string.Empty;
            note.MarkdownBody = note.MarkdownBody ?? string.Empty;
            note.Tags = note.Tags ?? new List<string>();
            note.CreatedUtc = NormalizeUtc(note.CreatedUtc);
            note.UpdatedUtc = NormalizeUtc(note.UpdatedUtc);
            normalizedNotes.Add(note);
        }

        _folders.Clear();
        _folders.AddRange(mergedFolders);

        _notes.Clear();
        _notes.AddRange(normalizedNotes);

        HasUnsavedChanges = false;
        if (parsed.SavedUtc.HasValue)
            LastSavedUtc = parsed.SavedUtc.Value;

        Changed?.Invoke();
    }

    private int FindIndexById(string? noteId)
    {
        if (string.IsNullOrWhiteSpace(noteId))
            return -1;

        for (int i = 0; i < _notes.Count; i++)
        {
            if (string.Equals(_notes[i].Id, noteId, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    private string ResolveCanonicalFolderId(string folderId)
    {
        return ResolveCanonicalFolderId(folderId, _folders);
    }

    private static string ResolveCanonicalFolderId(string folderId, List<NoteFolder> folders)
    {
        for (int i = 0; i < folders.Count; i++)
        {
            if (string.Equals(folders[i].Id, folderId, StringComparison.OrdinalIgnoreCase))
                return folders[i].Id;
        }

        return folderId;
    }

    private string NormalizeContentFolderId(string? folderId)
    {
        return NormalizeContentFolderId(folderId, _folders);
    }

    private static string NormalizeContentFolderId(string? folderId, List<NoteFolder> folders)
    {
        if (string.IsNullOrWhiteSpace(folderId))
            return EngineeringFolderId;

        string trimmed = folderId!.Trim();
        if (string.Equals(trimmed, AllFolderId, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, PinnedFolderId, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, TrashFolderId, StringComparison.OrdinalIgnoreCase))
        {
            return EngineeringFolderId;
        }

        return ResolveCanonicalFolderId(trimmed, folders);
    }

    private static List<NoteFolder> CreateDefaultFolders()
    {
        return new List<NoteFolder>
        {
            new(AllFolderId, "All Notes", "全部笔记", MacIconGlyph.FileText, isSystem: true),
            new(PinnedFolderId, "Pinned", "已置顶", MacIconGlyph.Pin, isSystem: true),
            new(EngineeringFolderId, "Engineering", "工程研发", MacIconGlyph.Code, isSystem: false),
            new(IdeasFolderId, "Ideas", "灵感随笔", MacIconGlyph.Lightbulb, isSystem: false),
            new(TrashFolderId, "Trash", "废纸篓", MacIconGlyph.Trash, isSystem: true)
        };
    }

    private static bool MatchesFolder(NoteDocument note, string folderId)
    {
        if (string.Equals(folderId, TrashFolderId, StringComparison.OrdinalIgnoreCase))
            return note.IsDeleted;

        if (note.IsDeleted)
            return false;

        if (string.Equals(folderId, AllFolderId, StringComparison.OrdinalIgnoreCase))
            return true;

        if (string.Equals(folderId, PinnedFolderId, StringComparison.OrdinalIgnoreCase))
            return note.IsPinned;

        return string.Equals(note.FolderId, folderId, StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchesSearch(NoteDocument note, string query)
    {
        if (ContainsIgnoreCase(note.Title, query) || ContainsIgnoreCase(note.MarkdownBody, query))
            return true;

        List<string>? tags = note.Tags;
        if (tags != null)
        {
            for (int i = 0; i < tags.Count; i++)
            {
                if (ContainsIgnoreCase(tags[i], query))
                    return true;
            }
        }

        return false;
    }

    private static bool ContainsIgnoreCase(string? text, string query)
    {
        return !string.IsNullOrEmpty(text) &&
               text!.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static int CompareNotesForDisplay(NoteDocument left, NoteDocument right)
    {
        int pinComparison = right.IsPinned.CompareTo(left.IsPinned);
        if (pinComparison != 0)
            return pinComparison;

        int updatedComparison = right.UpdatedUtc.CompareTo(left.UpdatedUtc);
        if (updatedComparison != 0)
            return updatedComparison;

        return string.Compare(left.Id, right.Id, StringComparison.Ordinal);
    }

    private static string FormatUtcIso8601(DateTime utc)
    {
        return NormalizeUtc(utc).ToString("O", CultureInfo.InvariantCulture);
    }

    private static DateTime NormalizeUtc(DateTime value)
    {
        if (value.Kind == DateTimeKind.Utc)
            return value;

        if (value.Kind == DateTimeKind.Local)
            return value.ToUniversalTime();

        return DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }

    private static bool TryParseUtcDateTime(string? value, out DateTime utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        if (!DateTime.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out DateTime parsed))
        {
            return false;
        }

        utc = NormalizeUtc(parsed);
        return true;
    }

    private static MacIconGlyph CoerceIconGlyph(int raw)
    {
        if (raw >= (int)MacIconGlyph.None && raw <= (int)MacIconGlyph.Meh)
            return (MacIconGlyph)raw;

        return MacIconGlyph.Folder;
    }

    private static MacIconGlyph ParseIconGlyphByName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return MacIconGlyph.Folder;

        switch (name!.Trim().ToLowerInvariant())
        {
            case "none":
                return MacIconGlyph.None;
            case "filetext":
                return MacIconGlyph.FileText;
            case "pin":
                return MacIconGlyph.Pin;
            case "code":
                return MacIconGlyph.Code;
            case "code2":
                return MacIconGlyph.Code2;
            case "terminal":
                return MacIconGlyph.Terminal;
            case "lightbulb":
                return MacIconGlyph.Lightbulb;
            case "sparkles":
                return MacIconGlyph.Sparkles;
            case "trash":
                return MacIconGlyph.Trash;
            case "folder":
                return MacIconGlyph.Folder;
            case "folderopen":
                return MacIconGlyph.FolderOpen;
            case "bookmark":
                return MacIconGlyph.Bookmark;
            case "star":
                return MacIconGlyph.Star;
            case "archive":
                return MacIconGlyph.Archive;
            case "book":
                return MacIconGlyph.Book;
            case "bookopen":
                return MacIconGlyph.BookOpen;
            case "tag":
                return MacIconGlyph.Tag;
            case "tags":
                return MacIconGlyph.Tags;
            case "inbox":
                return MacIconGlyph.Inbox;
            case "layers":
                return MacIconGlyph.Layers;
            case "overview":
                return MacIconGlyph.Overview;
            case "settings":
                return MacIconGlyph.Settings;
            default:
                return MacIconGlyph.Folder;
        }
    }

    private static bool IsHandledFileException(Exception ex)
    {
        return ex is IOException ||
               ex is UnauthorizedAccessException ||
               ex is ArgumentException ||
               ex is NotSupportedException ||
               ex is System.Security.SecurityException;
    }

    private sealed class ParsedStoreData
    {
        public List<NoteFolder> Folders { get; } = new();
        public List<NoteDocument> Notes { get; } = new();
        public bool HasNotes { get; set; }
        public DateTime? SavedUtc { get; set; }
    }

#if NET8_0_OR_GREATER
    private static bool TryParseStoreJson(string json, out ParsedStoreData parsed)
    {
        parsed = new ParsedStoreData();
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = MaxJsonDepth
            });

            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return false;

            foreach (JsonProperty prop in root.EnumerateObject())
            {
                string name = prop.Name;
                JsonElement value = prop.Value;

                if (string.Equals(name, "version", StringComparison.OrdinalIgnoreCase))
                {
                    if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int version) || version < 1)
                        return false;
                }
                else if (string.Equals(name, "savedUtc", StringComparison.OrdinalIgnoreCase))
                {
                    if (value.ValueKind == JsonValueKind.Null)
                        continue;

                    if (value.ValueKind != JsonValueKind.String || !TryParseUtcDateTime(value.GetString(), out DateTime savedUtc))
                        return false;

                    parsed.SavedUtc = savedUtc;
                }
                else if (string.Equals(name, "folders", StringComparison.OrdinalIgnoreCase))
                {
                    if (value.ValueKind == JsonValueKind.Null)
                        continue;

                    if (value.ValueKind != JsonValueKind.Array)
                        return false;

                    foreach (JsonElement folderElement in value.EnumerateArray())
                    {
                        if (!TryParseFolderElement(folderElement, out NoteFolder folder))
                            return false;

                        parsed.Folders.Add(folder);
                    }
                }
                else if (string.Equals(name, "notes", StringComparison.OrdinalIgnoreCase))
                {
                    if (value.ValueKind != JsonValueKind.Array)
                        return false;

                    parsed.HasNotes = true;
                    foreach (JsonElement noteElement in value.EnumerateArray())
                    {
                        if (!TryParseNoteElement(noteElement, out NoteDocument note))
                            return false;

                        parsed.Notes.Add(note);
                    }
                }
            }

            return parsed.HasNotes;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool TryParseFolderElement(JsonElement element, out NoteFolder folder)
    {
        folder = new NoteFolder();
        if (element.ValueKind != JsonValueKind.Object)
            return false;

        foreach (JsonProperty prop in element.EnumerateObject())
        {
            string name = prop.Name;
            JsonElement value = prop.Value;

            if (string.Equals(name, "id", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.Null)
                    folder.Id = string.Empty;
                else if (value.ValueKind == JsonValueKind.String)
                    folder.Id = value.GetString() ?? string.Empty;
                else
                    return false;
            }
            else if (string.Equals(name, "name", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.Null)
                    folder.Name = string.Empty;
                else if (value.ValueKind == JsonValueKind.String)
                    folder.Name = value.GetString() ?? string.Empty;
                else
                    return false;
            }
            else if (string.Equals(name, "chineseName", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.Null)
                    folder.ChineseName = string.Empty;
                else if (value.ValueKind == JsonValueKind.String)
                    folder.ChineseName = value.GetString() ?? string.Empty;
                else
                    return false;
            }
            else if (string.Equals(name, "icon", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int rawIcon))
                    folder.Icon = CoerceIconGlyph(rawIcon);
                else if (value.ValueKind == JsonValueKind.String)
                    folder.Icon = ParseIconGlyphByName(value.GetString());
                else if (value.ValueKind == JsonValueKind.Null)
                    folder.Icon = MacIconGlyph.Folder;
                else
                    return false;
            }
            else if (string.Equals(name, "isSystem", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.True)
                    folder.IsSystem = true;
                else if (value.ValueKind == JsonValueKind.False)
                    folder.IsSystem = false;
                else
                    return false;
            }
        }

        return true;
    }

    private static bool TryParseNoteElement(JsonElement element, out NoteDocument note)
    {
        DateTime now = DateTime.UtcNow;
        note = new NoteDocument
        {
            FolderId = EngineeringFolderId,
            CreatedUtc = now,
            UpdatedUtc = now
        };

        if (element.ValueKind != JsonValueKind.Object)
            return false;

        bool hasCreated = false;
        bool hasUpdated = false;

        foreach (JsonProperty prop in element.EnumerateObject())
        {
            string name = prop.Name;
            JsonElement value = prop.Value;

            if (string.Equals(name, "id", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.Null)
                    note.Id = string.Empty;
                else if (value.ValueKind == JsonValueKind.String)
                    note.Id = value.GetString() ?? string.Empty;
                else
                    return false;
            }
            else if (string.Equals(name, "folderId", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.Null)
                    note.FolderId = EngineeringFolderId;
                else if (value.ValueKind == JsonValueKind.String)
                    note.FolderId = value.GetString() ?? EngineeringFolderId;
                else
                    return false;
            }
            else if (string.Equals(name, "title", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.Null)
                    note.Title = string.Empty;
                else if (value.ValueKind == JsonValueKind.String)
                    note.Title = value.GetString() ?? string.Empty;
                else
                    return false;
            }
            else if (string.Equals(name, "markdownBody", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.Null)
                    note.MarkdownBody = string.Empty;
                else if (value.ValueKind == JsonValueKind.String)
                    note.MarkdownBody = value.GetString() ?? string.Empty;
                else
                    return false;
            }
            else if (string.Equals(name, "tags", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.Null)
                {
                    note.Tags = new List<string>();
                }
                else if (value.ValueKind == JsonValueKind.Array)
                {
                    var tags = new List<string>();
                    foreach (JsonElement tagElement in value.EnumerateArray())
                    {
                        if (tagElement.ValueKind != JsonValueKind.String)
                            return false;

                        string tag = tagElement.GetString() ?? string.Empty;
                        if (tag.Length > 0)
                            tags.Add(tag);
                    }

                    note.Tags = tags;
                }
                else
                {
                    return false;
                }
            }
            else if (string.Equals(name, "isPinned", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.True)
                    note.IsPinned = true;
                else if (value.ValueKind == JsonValueKind.False)
                    note.IsPinned = false;
                else
                    return false;
            }
            else if (string.Equals(name, "isDeleted", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.True)
                    note.IsDeleted = true;
                else if (value.ValueKind == JsonValueKind.False)
                    note.IsDeleted = false;
                else
                    return false;
            }
            else if (string.Equals(name, "createdUtc", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.Null)
                    continue;

                if (value.ValueKind != JsonValueKind.String || !TryParseUtcDateTime(value.GetString(), out DateTime createdUtc))
                    return false;

                note.CreatedUtc = createdUtc;
                hasCreated = true;
            }
            else if (string.Equals(name, "updatedUtc", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind == JsonValueKind.Null)
                    continue;

                if (value.ValueKind != JsonValueKind.String || !TryParseUtcDateTime(value.GetString(), out DateTime updatedUtc))
                    return false;

                note.UpdatedUtc = updatedUtc;
                hasUpdated = true;
            }
        }

        if (hasCreated && !hasUpdated)
            note.UpdatedUtc = note.CreatedUtc;
        else if (!hasCreated && hasUpdated)
            note.CreatedUtc = note.UpdatedUtc;

        return true;
    }
#else
    private static void AppendJsonString(StringBuilder sb, string? value)
    {
        sb.Append('"');
        if (!string.IsNullOrEmpty(value))
        {
            string source = value!;
            int length = source.Length;
            for (int i = 0; i < length; i++)
            {
                char c = source[i];
                switch (c)
                {
                    case '"':
                        sb.Append("\\\"");
                        break;
                    case '\\':
                        sb.Append("\\\\");
                        break;
                    case '\b':
                        sb.Append("\\b");
                        break;
                    case '\f':
                        sb.Append("\\f");
                        break;
                    case '\n':
                        sb.Append("\\n");
                        break;
                    case '\r':
                        sb.Append("\\r");
                        break;
                    case '\t':
                        sb.Append("\\t");
                        break;
                    default:
                        if (c < 0x20 ||
                            (char.IsHighSurrogate(c) && (i + 1 >= length || !char.IsLowSurrogate(source[i + 1]))) ||
                            (char.IsLowSurrogate(c) && (i == 0 || !char.IsHighSurrogate(source[i - 1]))))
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
        }
        sb.Append('"');
    }

    private static bool TryParseStoreJson(string json, out ParsedStoreData parsed)
    {
        var parser = new StrictRfc8259NoteParser(json);
        return parser.TryParseStore(out parsed);
    }

    /// <summary>
    /// Zero-dependency, reflection-free RFC 8259 JSON parser for .NET Framework 4.8.
    /// </summary>
    private struct StrictRfc8259NoteParser
    {
        private readonly string _json;
        private int _pos;

        public StrictRfc8259NoteParser(string json)
        {
            _json = json;
            _pos = 0;
        }

        public bool TryParseStore(out ParsedStoreData parsed)
        {
            parsed = new ParsedStoreData();
            if (!TryConsume('{'))
                return false;

            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == '}')
            {
                _pos++;
                SkipWhitespace();
                return false;
            }

            while (true)
            {
                if (!TryParseString(out string key))
                    return false;

                if (!TryConsume(':'))
                    return false;

                if (string.Equals(key, "version", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseInt32(out int version) || version < 1)
                        return false;
                }
                else if (string.Equals(key, "savedUtc", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryConsumeNull())
                    {
                        if (!TryParseString(out string savedText) || !TryParseUtcDateTime(savedText, out DateTime savedUtc))
                            return false;

                        parsed.SavedUtc = savedUtc;
                    }
                }
                else if (string.Equals(key, "folders", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryConsumeNull() && !TryParseFolderArray(parsed.Folders))
                        return false;
                }
                else if (string.Equals(key, "notes", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseNoteArray(parsed.Notes))
                        return false;

                    parsed.HasNotes = true;
                }
                else
                {
                    if (!TrySkipValue(depth: 1))
                        return false;
                }

                SkipWhitespace();
                if (_pos >= _json.Length)
                    return false;

                char next = _json[_pos];
                if (next == '}')
                {
                    _pos++;
                    break;
                }

                if (next != ',')
                    return false;

                _pos++;
            }

            SkipWhitespace();
            return _pos == _json.Length && parsed.HasNotes;
        }

        private bool TryParseFolderArray(List<NoteFolder> folders)
        {
            if (!TryConsume('['))
                return false;

            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == ']')
            {
                _pos++;
                return true;
            }

            while (true)
            {
                if (!TryParseFolderObject(out NoteFolder folder))
                    return false;

                folders.Add(folder);

                SkipWhitespace();
                if (_pos >= _json.Length)
                    return false;

                char next = _json[_pos];
                if (next == ']')
                {
                    _pos++;
                    return true;
                }

                if (next != ',')
                    return false;

                _pos++;
            }
        }

        private bool TryParseFolderObject(out NoteFolder folder)
        {
            folder = new NoteFolder();
            if (!TryConsume('{'))
                return false;

            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == '}')
            {
                _pos++;
                return true;
            }

            while (true)
            {
                if (!TryParseString(out string key))
                    return false;

                if (!TryConsume(':'))
                    return false;

                if (string.Equals(key, "id", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseNullableString(out string idValue))
                        return false;

                    folder.Id = idValue;
                }
                else if (string.Equals(key, "name", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseNullableString(out string nameValue))
                        return false;

                    folder.Name = nameValue;
                }
                else if (string.Equals(key, "chineseName", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseNullableString(out string zhValue))
                        return false;

                    folder.ChineseName = zhValue;
                }
                else if (string.Equals(key, "icon", StringComparison.OrdinalIgnoreCase))
                {
                    SkipWhitespace();
                    if (_pos >= _json.Length)
                        return false;

                    char first = _json[_pos];
                    if (first == '"')
                    {
                        if (!TryParseString(out string iconName))
                            return false;

                        folder.Icon = ParseIconGlyphByName(iconName);
                    }
                    else if (first == 'n')
                    {
                        if (!TryConsumeNull())
                            return false;

                        folder.Icon = MacIconGlyph.Folder;
                    }
                    else
                    {
                        if (!TryParseInt32(out int rawIcon))
                            return false;

                        folder.Icon = CoerceIconGlyph(rawIcon);
                    }
                }
                else if (string.Equals(key, "isSystem", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseBoolean(out bool isSystem))
                        return false;

                    folder.IsSystem = isSystem;
                }
                else
                {
                    if (!TrySkipValue(depth: 3))
                        return false;
                }

                SkipWhitespace();
                if (_pos >= _json.Length)
                    return false;

                char next = _json[_pos];
                if (next == '}')
                {
                    _pos++;
                    return true;
                }

                if (next != ',')
                    return false;

                _pos++;
            }
        }

        private bool TryParseNoteArray(List<NoteDocument> notes)
        {
            if (!TryConsume('['))
                return false;

            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == ']')
            {
                _pos++;
                return true;
            }

            while (true)
            {
                if (!TryParseNoteObject(out NoteDocument note))
                    return false;

                notes.Add(note);

                SkipWhitespace();
                if (_pos >= _json.Length)
                    return false;

                char next = _json[_pos];
                if (next == ']')
                {
                    _pos++;
                    return true;
                }

                if (next != ',')
                    return false;

                _pos++;
            }
        }

        private bool TryParseNoteObject(out NoteDocument note)
        {
            DateTime now = DateTime.UtcNow;
            note = new NoteDocument
            {
                FolderId = EngineeringFolderId,
                CreatedUtc = now,
                UpdatedUtc = now
            };

            if (!TryConsume('{'))
                return false;

            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == '}')
            {
                _pos++;
                return true;
            }

            bool hasCreated = false;
            bool hasUpdated = false;

            while (true)
            {
                if (!TryParseString(out string key))
                    return false;

                if (!TryConsume(':'))
                    return false;

                if (string.Equals(key, "id", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseNullableString(out string idValue))
                        return false;

                    note.Id = idValue;
                }
                else if (string.Equals(key, "folderId", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseNullableString(out string folderValue))
                        return false;

                    note.FolderId = string.IsNullOrEmpty(folderValue) ? EngineeringFolderId : folderValue;
                }
                else if (string.Equals(key, "title", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseNullableString(out string titleValue))
                        return false;

                    note.Title = titleValue;
                }
                else if (string.Equals(key, "markdownBody", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseNullableString(out string bodyValue))
                        return false;

                    note.MarkdownBody = bodyValue;
                }
                else if (string.Equals(key, "tags", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryConsumeNull())
                    {
                        note.Tags = new List<string>();
                    }
                    else
                    {
                        var tags = new List<string>();
                        if (!TryParseStringArray(tags))
                            return false;

                        note.Tags = tags;
                    }
                }
                else if (string.Equals(key, "isPinned", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseBoolean(out bool isPinned))
                        return false;

                    note.IsPinned = isPinned;
                }
                else if (string.Equals(key, "isDeleted", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryParseBoolean(out bool isDeleted))
                        return false;

                    note.IsDeleted = isDeleted;
                }
                else if (string.Equals(key, "createdUtc", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryConsumeNull())
                    {
                        if (!TryParseString(out string createdText) || !TryParseUtcDateTime(createdText, out DateTime createdUtc))
                            return false;

                        note.CreatedUtc = createdUtc;
                        hasCreated = true;
                    }
                }
                else if (string.Equals(key, "updatedUtc", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryConsumeNull())
                    {
                        if (!TryParseString(out string updatedText) || !TryParseUtcDateTime(updatedText, out DateTime updatedUtc))
                            return false;

                        note.UpdatedUtc = updatedUtc;
                        hasUpdated = true;
                    }
                }
                else
                {
                    if (!TrySkipValue(depth: 3))
                        return false;
                }

                SkipWhitespace();
                if (_pos >= _json.Length)
                    return false;

                char next = _json[_pos];
                if (next == '}')
                {
                    _pos++;
                    break;
                }

                if (next != ',')
                    return false;

                _pos++;
            }

            if (hasCreated && !hasUpdated)
                note.UpdatedUtc = note.CreatedUtc;
            else if (!hasCreated && hasUpdated)
                note.CreatedUtc = note.UpdatedUtc;

            return true;
        }

        private bool TryParseStringArray(List<string> destination)
        {
            if (!TryConsume('['))
                return false;

            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == ']')
            {
                _pos++;
                return true;
            }

            while (true)
            {
                if (!TryParseString(out string item))
                    return false;

                if (item.Length > 0)
                    destination.Add(item);

                SkipWhitespace();
                if (_pos >= _json.Length)
                    return false;

                char next = _json[_pos];
                if (next == ']')
                {
                    _pos++;
                    return true;
                }

                if (next != ',')
                    return false;

                _pos++;
            }
        }

        private bool TryParseNullableString(out string value)
        {
            if (TryConsumeNull())
            {
                value = string.Empty;
                return true;
            }

            return TryParseString(out value);
        }

        private bool TryParseString(out string value)
        {
            value = string.Empty;
            SkipWhitespace();
            if (_pos >= _json.Length || _json[_pos] != '"')
                return false;

            _pos++;
            int start = _pos;
            StringBuilder? sb = null;

            while (_pos < _json.Length)
            {
                char c = _json[_pos++];
                if (c == '"')
                {
                    value = sb != null ? sb.ToString() : _json.Substring(start, _pos - start - 1);
                    return true;
                }

                if (c < 0x20)
                    return false;

                if (c == '\\')
                {
                    if (sb == null)
                    {
                        sb = new StringBuilder(_pos - start + 16);
                        int prefixLen = _pos - start - 1;
                        if (prefixLen > 0)
                            sb.Append(_json, start, prefixLen);
                    }

                    if (_pos >= _json.Length)
                        return false;

                    char esc = _json[_pos++];
                    switch (esc)
                    {
                        case '"':
                            sb.Append('"');
                            break;
                        case '\\':
                            sb.Append('\\');
                            break;
                        case '/':
                            sb.Append('/');
                            break;
                        case 'b':
                            sb.Append('\b');
                            break;
                        case 'f':
                            sb.Append('\f');
                            break;
                        case 'n':
                            sb.Append('\n');
                            break;
                        case 'r':
                            sb.Append('\r');
                            break;
                        case 't':
                            sb.Append('\t');
                            break;
                        case 'u':
                            if (!TryReadHexQuad(out char unicodeChar))
                                return false;

                            sb.Append(unicodeChar);
                            break;
                        default:
                            return false;
                    }
                }
                else if (sb != null)
                {
                    sb.Append(c);
                }
            }

            return false;
        }

        private bool TryReadHexQuad(out char ch)
        {
            ch = '\0';
            if (_pos + 4 > _json.Length)
                return false;

            int code = 0;
            for (int i = 0; i < 4; i++)
            {
                int digit = HexValue(_json[_pos + i]);
                if (digit < 0)
                    return false;

                code = (code << 4) | digit;
            }

            _pos += 4;
            ch = (char)code;
            return true;
        }

        private static int HexValue(char c)
        {
            if (c >= '0' && c <= '9')
                return c - '0';
            if (c >= 'a' && c <= 'f')
                return c - 'a' + 10;
            if (c >= 'A' && c <= 'F')
                return c - 'A' + 10;
            return -1;
        }

        private bool TryParseBoolean(out bool value)
        {
            value = false;
            if (TryMatchLiteral("true"))
            {
                value = true;
                return true;
            }

            if (TryMatchLiteral("false"))
            {
                value = false;
                return true;
            }

            return false;
        }

        private bool TryConsumeNull()
        {
            return TryMatchLiteral("null");
        }

        private bool TryParseInt32(out int value)
        {
            value = 0;
            SkipWhitespace();
            int start = _pos;
            if (_pos >= _json.Length)
                return false;

            if (_json[_pos] == '-')
                _pos++;

            if (_pos >= _json.Length)
                return false;

            char firstDigit = _json[_pos];
            if (firstDigit == '0')
            {
                _pos++;
                if (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    return false;
            }
            else if (firstDigit >= '1' && firstDigit <= '9')
            {
                _pos++;
                while (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    _pos++;
            }
            else
            {
                return false;
            }

            if (_pos < _json.Length && (_json[_pos] == '.' || _json[_pos] == 'e' || _json[_pos] == 'E'))
                return false;

            string token = _json.Substring(start, _pos - start);
            return int.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        }

        private bool TrySkipValue(int depth)
        {
            if (depth > MaxJsonDepth)
                return false;

            SkipWhitespace();
            if (_pos >= _json.Length)
                return false;

            char c = _json[_pos];
            if (c == '"')
                return TryParseString(out _);

            if (c == '{')
                return TrySkipObject(depth + 1);

            if (c == '[')
                return TrySkipArray(depth + 1);

            if (c == 't')
                return TryMatchLiteral("true");

            if (c == 'f')
                return TryMatchLiteral("false");

            if (c == 'n')
                return TryMatchLiteral("null");

            if (c == '-' || (c >= '0' && c <= '9'))
                return TrySkipNumber();

            return false;
        }

        private bool TrySkipObject(int depth)
        {
            if (depth > MaxJsonDepth || !TryConsume('{'))
                return false;

            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == '}')
            {
                _pos++;
                return true;
            }

            while (true)
            {
                if (!TryParseString(out _))
                    return false;

                if (!TryConsume(':'))
                    return false;

                if (!TrySkipValue(depth))
                    return false;

                SkipWhitespace();
                if (_pos >= _json.Length)
                    return false;

                char next = _json[_pos];
                if (next == '}')
                {
                    _pos++;
                    return true;
                }

                if (next != ',')
                    return false;

                _pos++;
            }
        }

        private bool TrySkipArray(int depth)
        {
            if (depth > MaxJsonDepth || !TryConsume('['))
                return false;

            SkipWhitespace();
            if (_pos < _json.Length && _json[_pos] == ']')
            {
                _pos++;
                return true;
            }

            while (true)
            {
                if (!TrySkipValue(depth))
                    return false;

                SkipWhitespace();
                if (_pos >= _json.Length)
                    return false;

                char next = _json[_pos];
                if (next == ']')
                {
                    _pos++;
                    return true;
                }

                if (next != ',')
                    return false;

                _pos++;
            }
        }

        private bool TrySkipNumber()
        {
            if (_pos < _json.Length && _json[_pos] == '-')
                _pos++;

            if (_pos >= _json.Length)
                return false;

            char c = _json[_pos];
            if (c == '0')
            {
                _pos++;
                if (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    return false;
            }
            else if (c >= '1' && c <= '9')
            {
                _pos++;
                while (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    _pos++;
            }
            else
            {
                return false;
            }

            if (_pos < _json.Length && _json[_pos] == '.')
            {
                _pos++;
                int fracStart = _pos;
                while (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    _pos++;

                if (_pos == fracStart)
                    return false;
            }

            if (_pos < _json.Length && (_json[_pos] == 'e' || _json[_pos] == 'E'))
            {
                _pos++;
                if (_pos < _json.Length && (_json[_pos] == '+' || _json[_pos] == '-'))
                    _pos++;

                int expStart = _pos;
                while (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    _pos++;

                if (_pos == expStart)
                    return false;
            }

            return true;
        }

        private bool TryConsume(char expected)
        {
            SkipWhitespace();
            if (_pos >= _json.Length || _json[_pos] != expected)
                return false;

            _pos++;
            return true;
        }

        private bool TryMatchLiteral(string literal)
        {
            SkipWhitespace();
            if (_pos + literal.Length > _json.Length)
                return false;

            for (int i = 0; i < literal.Length; i++)
            {
                if (_json[_pos + i] != literal[i])
                    return false;
            }

            _pos += literal.Length;
            return true;
        }

        private void SkipWhitespace()
        {
            while (_pos < _json.Length)
            {
                char c = _json[_pos];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                    _pos++;
                else
                    break;
            }
        }
    }
#endif
}
