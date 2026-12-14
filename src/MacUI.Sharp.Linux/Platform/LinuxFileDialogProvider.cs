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
/// Probes <c>zenity</c> and <c>kdialog</c> cleanly via <see cref="Process"/> without shell execution,
/// and provides pure RFC-8089 <c>file://</c> URI and CLI argument helpers for testing and X11 drag-and-drop.
/// </summary>
public sealed class LinuxFileDialogProvider : IMacFileDialogProvider
{
    private const int DefaultProcessTimeoutMs = 10 * 60 * 1000;
    private const int VersionProbeTimeoutMs = 1500;
    private const int StdoutDrainGraceMs = 500;

    private static readonly object s_probeSync = new();
    private static bool s_toolsProbed;
    private static string? s_zenityPath;
    private static string? s_kdialogPath;
    private static bool s_zenityVersionProbed;
    private static bool s_zenitySupportsConfirmOverwrite;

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
    /// Gets a value indicating whether at least one supported Linux native dialog tool (<c>zenity</c> or <c>kdialog</c>) is available.
    /// </summary>
    public static bool IsAvailable => PlatformInfo.IsLinux && (!string.IsNullOrEmpty(ZenityPath) || !string.IsNullOrEmpty(KDialogPath));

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
        if (RunProcessCaptureStdout(zenityPath!, new[] { "--version" }, VersionProbeTimeoutMs, out int exitCode, out string stdout) &&
            exitCode == 0)
        {
            supported = ParseZenitySupportsConfirmOverwrite(stdout);
        }

        lock (s_probeSync)
        {
            s_zenitySupportsConfirmOverwrite = supported;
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
        if (!int.TryParse(majorToken, NumberStyles.Integer, CultureInfo.InvariantCulture, out int major))
            return false;

        return major > 0 && major < 4;
    }

    /// <inheritdoc />
    public MacFileDialogResult ShowOpenFileDialog(MacOpenFileOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        if (!PlatformInfo.IsLinux)
            return MacFileDialogResult.Cancelled;

        EnsureToolsProbed();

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

        if (!string.IsNullOrEmpty(s_zenityPath))
        {
            IReadOnlyList<string> args = BuildZenityArgs(options, includeConfirmOverwrite: SupportsZenityConfirmOverwrite());
            return ExecuteDialogProcess(s_zenityPath!, args, allowMultiple: false, defaultExtension: options.DefaultExtension);
        }

        if (!string.IsNullOrEmpty(s_kdialogPath))
        {
            IReadOnlyList<string> args = BuildKDialogArgs(options);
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

        if (options.OwnerHandle != IntPtr.Zero)
            args.Add("--attach=" + FormatOwnerHandle(options.OwnerHandle));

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

        if (options.OwnerHandle != IntPtr.Zero)
            args.Add("--attach=" + FormatOwnerHandle(options.OwnerHandle));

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

        if (options.OwnerHandle != IntPtr.Zero)
            args.Add("--attach=" + FormatOwnerHandle(options.OwnerHandle));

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

        if (options.OwnerHandle != IntPtr.Zero)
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

        if (options.OwnerHandle != IntPtr.Zero)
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

        if (options.OwnerHandle != IntPtr.Zero)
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

    private static MacFileDialogResult ExecuteDialogProcess(
        string executablePath,
        IReadOnlyList<string> args,
        bool allowMultiple,
        string? defaultExtension)
    {
        if (!RunProcessCaptureStdout(executablePath, args, DefaultProcessTimeoutMs, out int exitCode, out string stdout) ||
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

    private static bool RunProcessCaptureStdout(
        string executablePath,
        IReadOnlyList<string> args,
        int timeoutMs,
        out int exitCode,
        out string stdout)
    {
        exitCode = -1;
        stdout = string.Empty;

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };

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

            using Process? proc = Process.Start(startInfo);
            if (proc == null)
                return false;

            var stdoutLock = new object();
            var stdoutBuilder = new StringBuilder();
            int completedDisposed = 0;
            using var stdoutCompleted = new ManualResetEventSlim(false);

            try
            {
                // Read BOTH stdout and stderr asynchronously BEFORE WaitForExit(timeoutMs) so a hung child
                // process can never block ReadToEnd() past the configured timeout.
                proc.OutputDataReceived += (_, e) =>
                {
                    if (e.Data == null)
                    {
                        if (Volatile.Read(ref completedDisposed) == 0)
                        {
                            try { stdoutCompleted.Set(); } catch (ObjectDisposedException) { }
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
                proc.ErrorDataReceived += (_, _) => { };

                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                if (!proc.WaitForExit(timeoutMs))
                {
                    try { proc.Kill(); } catch { }
                    try { proc.CancelOutputRead(); } catch { }
                    try { proc.CancelErrorRead(); } catch { }
                    return false;
                }

                // Wait briefly for async stdout reader EOF after process exit (bounded so inherited pipes never hang).
                stdoutCompleted.Wait(StdoutDrainGraceMs);
                exitCode = proc.ExitCode;

                lock (stdoutLock)
                    stdout = stdoutBuilder.ToString();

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
