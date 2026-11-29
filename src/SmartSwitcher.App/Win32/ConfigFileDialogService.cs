using System.Windows.Forms;

namespace SmartSwitcher.App.Win32;

public sealed class ConfigFileDialogService
{
    public Task<string?> ShowSaveConfigDialogAsync(string defaultFileName = "smartswitcher-profile.ssconfig") =>
        RunStaDialogAsync(() =>
        {
            using var dlg = new SaveFileDialog
            {
                Title = "Экспорт профиля SmartSwitcher",
                Filter = "Профиль SmartSwitcher (*.ssconfig)|*.ssconfig|JSON файл (*.json)|*.json|Все файлы (*.*)|*.*",
                DefaultExt = "ssconfig",
                AddExtension = true,
                FileName = defaultFileName
            };
            return dlg.ShowDialog() == DialogResult.OK ? dlg.FileName : null;
        });

    public Task<string?> ShowOpenConfigDialogAsync() =>
        RunStaDialogAsync(() =>
        {
            using var dlg = new OpenFileDialog
            {
                Title = "Импорт профиля SmartSwitcher",
                Filter = "Профиль SmartSwitcher (*.ssconfig)|*.ssconfig|JSON файл (*.json)|*.json|Все файлы (*.*)|*.*",
                DefaultExt = "ssconfig",
                CheckFileExists = true
            };
            return dlg.ShowDialog() == DialogResult.OK ? dlg.FileName : null;
        });

    private static Task<string?> RunStaDialogAsync(Func<string?> func)
    {
        var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                Application.EnableVisualStyles();
                tcs.TrySetResult(func());
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"FileDialog error: {ex.Message}");
                tcs.TrySetResult(null);
            }
        })
        {
            IsBackground = true,
            Name = "SmartSwitcher.FileDialog"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }
}
