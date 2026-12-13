namespace Quotinator.Data.Testing.Database;

/// <summary>
/// Makes one file impossible to remove until disposed, on whichever platform the test runs (#534).
/// <para>
/// What decides whether a file can be removed differs by platform. On Windows a file marked read-only
/// cannot be deleted. On Linux and macOS the file's own attributes play no part: removing a directory
/// entry needs write permission on the directory that holds it, so it is the directory that loses
/// that permission here. The tests that needed an unremovable file used only the Windows mechanism,
/// and on Linux the file was simply removed, which CI first showed once it ran on a branch.
/// </para>
/// <para>
/// A process running as root removes the file regardless of the directory's permissions. Every test
/// using this asserts that the file survived, so a run as root fails visibly instead of passing.
/// </para>
/// </summary>
/// <param name="file">The file to protect. It must already exist.</param>
public sealed class RemovalDenial(string file) : IDisposable
{
    private readonly UnixFileMode? _directoryMode = Deny(file);

    /// <summary>Lifts the denial, so the file and its directory can be removed again.</summary>
    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
        {
            if (File.Exists(file))
                File.SetAttributes(file, FileAttributes.Normal);
        }
        else if (_directoryMode is UnixFileMode mode)
        {
            File.SetUnixFileMode(DirectoryOf(file), mode);
        }
    }

    private static UnixFileMode? Deny(string file)
    {
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(file, FileAttributes.ReadOnly);
            return null;
        }

        string directory = DirectoryOf(file);
        UnixFileMode mode = File.GetUnixFileMode(directory);
        File.SetUnixFileMode(directory, mode & ~(UnixFileMode.UserWrite | UnixFileMode.GroupWrite | UnixFileMode.OtherWrite));
        return mode;
    }

    private static string DirectoryOf(string file) => Path.GetDirectoryName(Path.GetFullPath(file))!;
}
