using System.Diagnostics;
using System.ComponentModel;
using System.Text;

namespace PharmaChat.Infrastructure.Documents;

internal static class PdfExtractionProcess
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private const int MaxOutputBytes = 16 * 1024 * 1024;
    private static readonly HashSet<string> Errors =
        ["document_pdf_invalid", "document_pdf_no_text", "document_protected", "document_resource_limit"];

    public static async Task<string> ExtractAsync(MemoryStream input, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        var directory = Path.Combine(Path.GetTempPath(), "pharmachat-pdf-" + Guid.NewGuid().ToString("N"));
        var source = Path.Combine(directory, "source.pdf");
        var output = Path.Combine(directory, "draft.md");
        using var process = new Process();
        var started = false;
        try
        {
            if (OperatingSystem.IsWindows()) Directory.CreateDirectory(directory);
            else Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            await File.WriteAllBytesAsync(source, input.ToArray(), ct);
            var worker = Path.Combine(AppContext.BaseDirectory, "PharmaChat.DocumentWorker.dll");
            if (!File.Exists(worker)) throw new IOException("PDF extraction worker is unavailable.");
            var info = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = directory
            };
            info.ArgumentList.Add(worker);
            info.ArgumentList.Add(source);
            info.ArgumentList.Add(output);
            info.Environment.Clear();
            foreach (var key in new[] { "PATH", "SystemRoot", "WINDIR", "DOTNET_ROOT", "DOTNET_ROOT_X64", "TEMP", "TMP" })
                if (Environment.GetEnvironmentVariable(key) is { } value) info.Environment[key] = value;
            info.Environment["DOTNET_GCHeapHardLimit"] = "10000000"; // Hex:256MiB managed heap, separate from process/native overhead.
            info.Environment["DOTNET_GCServer"] = "0";
            info.Environment["DOTNET_DbgEnableMiniDump"] = "0";
            info.Environment["PHARMACHAT_SKIP_DOTENV"] = "1";
            process.StartInfo = info;
            started = process.Start();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(30));
            var stdout = ReadBoundedAsync(process, process.StandardOutput.BaseStream, 1024, deadline.Token);
            var stderr = ReadBoundedAsync(process, process.StandardError.BaseStream, 4096, deadline.Token);
            try
            {
                await Task.WhenAll(process.WaitForExitAsync(deadline.Token), stdout, stderr);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new DocumentValidationException("document_resource_limit");
            }
            var code = (await stdout).Trim();
            if (process.ExitCode == 2 && Errors.Contains(code)) throw new DocumentValidationException(code);
            if (process.ExitCode != 0 || !File.Exists(output) || new FileInfo(output).Length > MaxOutputBytes)
                throw new DocumentValidationException("document_resource_limit");
            var text = await File.ReadAllTextAsync(output, new UTF8Encoding(false, true), ct);
            if (string.IsNullOrWhiteSpace(text)) throw new DocumentValidationException("document_pdf_no_text");
            return text;
        }
        catch (Win32Exception error)
        {
            throw new IOException("PDF extraction worker could not start.", error);
        }
        finally
        {
            try
            {
                if (started && !process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync(CancellationToken.None);
                }
            }
            finally
            {
                try { File.Delete(source); File.Delete(output); if (Directory.Exists(directory)) Directory.Delete(directory); }
                finally { Gate.Release(); }
            }
        }
    }

    private static async Task<string> ReadBoundedAsync(Process process, Stream stream, int limit, CancellationToken ct)
    {
        using var bytes = new MemoryStream();
        var buffer = new byte[256];
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) != 0)
        {
            if (bytes.Length + read > limit)
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                throw new DocumentValidationException("document_resource_limit");
            }
            bytes.Write(buffer, 0, read);
        }
        return Encoding.UTF8.GetString(bytes.GetBuffer(), 0, (int)bytes.Length);
    }
}
