using System.Security.Cryptography;
using System.Text;

namespace MatStudyDesktop.Core.Infrastructure;

/// <summary>The last answers of the server, for the next start and for the time without a connection. They go when this computer is disconnected.</summary>
public sealed class KeptAnswers(string folder)
{
    /// <summary>What nobody has asked for that long is of no use any more.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromDays(60);
    /// <summary>What is larger is a photo and stays on the disk only.</summary>
    private const int Small = 100_000;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, byte[]> _read = [];

    public byte[]? Read(string path)
    {
        lock (_gate)
        {
            if (_read.TryGetValue(path, out var known)) return known;
            try
            {
                if (!File.Exists(FileOf(path))) return null;
                var answer = File.ReadAllBytes(FileOf(path));
                if (answer.Length < Small) _read[path] = answer;
                return answer;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return null; }
        }
    }

    /// <returns>True when it says something else than the one before.</returns>
    public bool Save(string path, byte[] answer)
    {
        lock (_gate)
        {
            if (Read(path) is { } known && known.AsSpan().SequenceEqual(answer)) return false;
            if (answer.Length < Small) _read[path] = answer;
            else _read.Remove(path);
            try
            {
                if (OperatingSystem.IsWindows()) Directory.CreateDirectory(folder);
                else Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                File.WriteAllBytes(FileOf(path) + ".new", answer);
                File.Move(FileOf(path) + ".new", FileOf(path), overwrite: true);
            }
            // A full disk: the window works without it.
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            return true;
        }
    }

    /// <summary>When the answer came.</summary>
    public DateTimeOffset? Time(string path) => File.Exists(FileOf(path)) ? File.GetLastWriteTimeUtc(FileOf(path)) : null;

    /// <summary>It was asked again and is still the same.</summary>
    public void Touch(string path)
    {
        try { if (File.Exists(FileOf(path))) File.SetLastWriteTimeUtc(FileOf(path), DateTime.UtcNow); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _read.Clear();
            if (!Directory.Exists(folder)) return;
            foreach (var file in Directory.GetFiles(folder))
            {
                // Another program may hold one for a moment; the others go all the same.
                for (var attempt = 1; attempt <= 3; attempt++)
                {
                    try { File.Delete(file); break; }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { Thread.Sleep(100); }
                }
            }
        }
    }

    public void CleanUp()
    {
        lock (_gate)
        {
            if (!Directory.Exists(folder)) return;
            try { foreach (var file in new DirectoryInfo(folder).EnumerateFiles().Where(file => DateTime.UtcNow - file.LastWriteTimeUtc > Limit).ToList()) file.Delete(); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
    }

    private string FileOf(string path) => Path.Combine(folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..32]);
}
