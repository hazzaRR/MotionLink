using System.Text.Json;
using MotionLink.Models;

namespace MotionLink.Services;

public sealed class DiagnosticCaptureStore
{
    private const int MaxFileBytes = 16 * 1024 * 1024;
    private static string CapturePath => Path.Combine(FileSystem.AppDataDirectory, "last-telemetry-capture.json");

    public bool HasCapture => File.Exists(CapturePath);

    public async Task SaveAsync(DiagnosticCapture capture)
    {
        string temporaryPath = CapturePath + ".tmp";
        try
        {
            await using (var stream = File.Create(temporaryPath))
                await JsonSerializer.SerializeAsync(stream, capture);

            File.Move(temporaryPath, CapturePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    public async Task<DiagnosticCapture> ReadLastAsync()
    {
        await using var stream = File.OpenRead(CapturePath);
        return await ReadAsync(stream);
    }

    public async Task<string> PrepareShareAsync()
    {
        string folder = Path.Combine(FileSystem.CacheDirectory, "sharing-root");
        Directory.CreateDirectory(folder);
        string target = Path.Combine(folder, "motionlink-telemetry.json");
        await using var input = File.OpenRead(CapturePath);
        await using var output = File.Create(target);
        await input.CopyToAsync(output);
        return target;
    }

    public async Task<DiagnosticCapture> ReadAsync(Stream stream)
    {
        using var buffer = new MemoryStream();
        byte[] block = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(block)) > 0)
        {
            if (buffer.Length + read > MaxFileBytes)
                throw new InvalidDataException("Telemetry file exceeds 16 MB.");
            buffer.Write(block, 0, read);
        }

        buffer.Position = 0;
        var capture = await JsonSerializer.DeserializeAsync<DiagnosticCapture>(buffer);
        if (capture is not { Version: DiagnosticCapture.CurrentVersion, Samples.Length: <= DiagnosticCapture.MaxSamples })
            throw new InvalidDataException("Unsupported or invalid MotionLink telemetry capture.");

        return capture;
    }
}
