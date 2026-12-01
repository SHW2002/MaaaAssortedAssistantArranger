using System.Windows;
using System.Windows.Controls;

namespace Game_Daily_Routine_Launcher.Views;

public partial class TaskLogMonitoringSettingsView : UserControl
{
    public TaskLogMonitoringSettingsView() => InitializeComponent();

    private async void OnCopyTaskRelayUrlClicked(object sender, RoutedEventArgs e)
    {
        if (DataContext is not GameTaskViewModel task || Window.GetWindow(this)?.DataContext is not MainViewModel vm)
            return;

        var url = WebhookRelayRoute.BuildTaskRelayUrl(vm.WebhookRelayPort, vm.WebhookRelaySourceUrl, task.Id);
        if (url is null)
        {
            MessageBox.Show("请先在推送设置中填写有效的中转端口和原请求 URL。", "Webhook 中转");
            return;
        }

        if (!await ClipboardService.TrySetTextAsync(url, retryCount: 4, delayMs: 25))
            MessageBox.Show("复制失败，请稍后重试。", "Webhook 中转");
    }
}
