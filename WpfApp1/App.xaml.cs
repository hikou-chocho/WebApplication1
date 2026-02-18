using Microsoft.AspNetCore.Builder;
using System.Threading;
using System.Windows;
using WpfApp1.Mcp;

namespace WpfApp1;

public partial class App : Application
{
    private readonly CancellationTokenSource _cts = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // WPF ウィンドウを手動表示（StartupUri 削除の代替）
        new MainWindow().Show();

        // MCP サーバをバックグラウンドで起動
        Task.Run(() => RunMcpServerAsync(_cts.Token));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _cts.Cancel();
        base.OnExit(e);
    }

    private static async Task RunMcpServerAsync(CancellationToken token)
    {
        var registry = new McpToolRegistry()
            .Register(typeof(SampleTools));

        var handler = new McpHttpHandler(registry);

        var app = WebApplication.CreateBuilder().Build();

        app.MapPost("/mcp", handler.HandleAsync);

        await app.RunAsync("http://localhost:5050");
    }
}
