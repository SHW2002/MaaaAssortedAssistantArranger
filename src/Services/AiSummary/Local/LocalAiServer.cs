using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;

namespace Game_Daily_Routine_Launcher;

internal sealed class LocalAiServer : IAsyncDisposable
{
    private readonly Process _process;
    private readonly OwnedProcessJob _job;
    private readonly StringBuilder _startupOutput = new();
    private bool _collectStartupOutput = true;
    private bool _started;
    private bool _assignedToJob;

    private LocalAiServer(ProcessStartInfo startInfo, Uri endpoint, string apiKey)
    {
        Endpoint = endpoint;
        _job = OwnedProcessJob.Create();
        _process = new Process { StartInfo = startInfo };
        _process.ErrorDataReceived += (_, args) =>
        {
            lock (_startupOutput)
            {
                if (!_collectStartupOutput || args.Data is null)
                    return;
                _startupOutput.AppendLine(args.Data);
                if (_startupOutput.Length > 2400)
                    _startupOutput.Remove(0, _startupOutput.Length - 2400);
            }
        };
        Client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = endpoint,
            Timeout = Timeout.InfiniteTimeSpan
        };
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
    }

    public HttpClient Client { get; }
    public Uri Endpoint { get; }
    public bool IsRunning => _started && !_process.HasExited;

    public static async Task<LocalAiServer> StartAsync(string executable, string modelPath, CancellationToken cancellationToken)
    {
        if (!File.Exists(executable))
            throw new InvalidOperationException("找不到本地推理程序，请将 llama.cpp 放在安装目录的 components/llama.cpp 文件夹中。");

        int port;
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        var apiKey = Guid.NewGuid().ToString("N");
        var startInfo = new ProcessStartInfo(executable)
        {
            WorkingDirectory = Path.GetDirectoryName(executable)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        string[] arguments =
        [
            "--model", modelPath, "--host", "127.0.0.1", "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--api-key", apiKey, "--parallel", "1", "--ctx-size", "32768", "--split-mode", "none",
            "--n-gpu-layers", "auto", "--fit", "on", "--fit-target", "1024", "--reasoning", "off",
            "--no-webui", "--no-context-shift"
        ];
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        var server = new LocalAiServer(startInfo, new Uri($"http://127.0.0.1:{port}/"), apiKey);
        try
        {
            if (!server._process.Start())
                throw new InvalidOperationException("本地推理程序启动失败。");
            server._started = true;
            server._job.Assign(server._process);
            server._assignedToJob = true;
            server._process.BeginErrorReadLine();
            await server.WaitUntilReadyAsync(cancellationToken);
            return server;
        }
        catch
        {
            await server.DisposeAsync();
            throw;
        }
    }

    private async Task WaitUntilReadyAsync(CancellationToken cancellationToken)
    {
        while (IsRunning)
        {
            try
            {
                using var response = await Client.GetAsync("health", cancellationToken);
                if (response.IsSuccessStatusCode && IsRunning)
                {
                    lock (_startupOutput)
                        _collectStartupOutput = false;
                    return;
                }
            }
            catch (HttpRequestException)
            {
            }

            await Task.Delay(250, cancellationToken);
        }

        await _process.WaitForExitAsync(cancellationToken);
        lock (_startupOutput)
            throw new InvalidOperationException($"本地推理程序启动失败（退出码 {_process.ExitCode}）。{Environment.NewLine}{_startupOutput}");
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        _job.Dispose();
        try
        {
            if (_started && !_assignedToJob && !_process.HasExited)
                _process.Kill(entireProcessTree: true);
            if (_started)
                await _process.WaitForExitAsync();
        }
        catch (InvalidOperationException) when (_started && _process.HasExited)
        {
        }
        finally
        {
            _process.Dispose();
        }
    }
}
