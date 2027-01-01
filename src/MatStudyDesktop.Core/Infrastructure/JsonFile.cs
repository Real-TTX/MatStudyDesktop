using System.Text.Json;
using System.Text.Json.Serialization;

namespace MatStudyDesktop.Core.Infrastructure;

/// <summary>A small file with one object. It is written beside the old one and then takes its place, so a power cut never leaves half of it.</summary>
public sealed class JsonFile<T>(string path) where T : class, new()
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter() } };
    private readonly Lock _gate = new();
    private T? _value;

    public T Read()
    {
        lock (_gate) return _value ?? Load() ?? new T();
    }

    /// <summary>It counts here also when it cannot be written (a full disk, a virus scanner): the next change writes it all.</summary>
    public T Update(Func<T, T> change)
    {
        lock (_gate)
        {
            // What could not be read is not replaced by the preset.
            if ((_value ?? Load()) is not { } now) return change(new T());
            _value = change(now);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using (var stream = new FileStream(path + ".new", FileMode.Create, FileAccess.Write))
                {
                    JsonSerializer.Serialize(stream, _value, Options);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(path + ".new", path, overwrite: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            return _value;
        }
    }

    /// <summary>Null while another program holds the file.</summary>
    private T? Load()
    {
        try { return _value = File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), Options) ?? new T() : new T(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return null; }
        catch (JsonException)
        {
            // Kept for whoever wants to look; MatStudy begins again with the preset.
            try { File.Move(path, path + ".broken", overwrite: true); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            return _value = new T();
        }
    }
}
