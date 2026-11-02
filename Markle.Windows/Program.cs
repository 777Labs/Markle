using System.Collections.Frozen;
using System.IO.Pipes;
using System.Text;

namespace Markle.Windows;

internal static class Program
{
    private const string MutexName = @"Local\Markle.Windows.SingleInstance";
    private const string PipeName = "Markle.Windows.OpenFile";

    internal static readonly FrozenSet<string> MarkdownExtensions =
        new[] { ".md", ".markdown", ".mdown" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    [STAThread]
    private static void Main(string[] args)
    {
        var initialPath = args.FirstOrDefault(IsMarkdownPath);
        using var mutex = new Mutex(initiallyOwned: true, MutexName, out var isFirstInstance);
        if (!isFirstInstance)
        {
            SendOpenRequest(initialPath);
            return;
        }

        ApplicationConfiguration.Initialize();
        using var cancellation = new CancellationTokenSource();
        using var form = new MainForm(initialPath);
        var server = Task.Run(() => RunPipeServerAsync(form, cancellation.Token));
        Application.Run(form);
        cancellation.Cancel();
        try { server.Wait(TimeSpan.FromSeconds(1)); } catch { }
    }

    internal static bool IsMarkdownPath(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        !value.StartsWith("--", StringComparison.Ordinal) &&
        MarkdownExtensions.Contains(Path.GetExtension(value));

    private static void SendOpenRequest(string? path)
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.None);
                client.Connect(500);
                using var writer = new StreamWriter(client, new UTF8Encoding(false), 1024, leaveOpen: true);
                writer.WriteLine(path ?? string.Empty);
                writer.Flush();
                return;
            }
            catch (TimeoutException) { Thread.Sleep(150); }
            catch (IOException) { Thread.Sleep(150); }
        }
    }

    private static async Task RunPipeServerAsync(MainForm form, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(
                    PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(token);
                using var reader = new StreamReader(server, new UTF8Encoding(false), false, 1024, leaveOpen: true);
                var path = await reader.ReadLineAsync(token);
                form.AcceptOpenRequest(path);
            }
            catch (OperationCanceledException) { break; }
            catch (IOException) { try { await Task.Delay(100, token); } catch (OperationCanceledException) { break; } }
            catch (ObjectDisposedException) { break; }
        }
    }
}
