using System.IO;
using System.Windows.Forms;
using SmartSwitcher.Core.Models;
using SmartSwitcher.Core.Services;

namespace SmartSwitcher.App.Win32;

public sealed record ConfigTransferResult(
    bool Success,
    bool Cancelled,
    string? StatusMessage,
    AppSettings? ImportedSettings = null);

public sealed class ConfigFileDialogService
{
    public async Task<ConfigTransferResult> ExportProfileAsync(AppSettings settings)
    {
        var path = await ShowSaveConfigDialogAsync();
        if (string.IsNullOrWhiteSpace(path))
            return new ConfigTransferResult(false, Cancelled: true, null);

        try
        {
            var json = SmartConfigSerializer.ExportJson(settings);
            await File.WriteAllTextAsync(path, json);
            var fileName = Path.GetFileName(path);
            return new ConfigTransferResult(true, Cancelled: false, $"Сохранено: {fileName}");
        }
        catch (Exception ex)
        {
            return new ConfigTransferResult(false, Cancelled: false, $"Ошибка: {ex.Message}");
        }
    }

    public async Task<ConfigTransferResult> ImportProfileAsync(AppSettings currentSettings)
    {
        var path = await ShowOpenConfigDialogAsync();
        if (string.IsNullOrWhiteSpace(path))
            return new ConfigTransferResult(false, Cancelled: true, null);

        try
        {
            var json = await File.ReadAllTextAsync(path);
            if (SmartConfigSerializer.TryImportJson(json, currentSettings, out var imported, out var err) && imported is not null)
            {
                var fileName = Path.GetFileName(path);
                return new ConfigTransferResult(true, Cancelled: false, $"Импортировано: {fileName}", imported);
            }

            return new ConfigTransferResult(false, Cancelled: false, err ?? "Некорректный файл .ssconfig");
        }
        catch (Exception ex)
        {
            return new ConfigTransferResult(false, Cancelled: false, $"Ошибка: {ex.Message}");
        }
    }

    private Task<string?> ShowSaveConfigDialogAsync(string defaultFileName = "smartswitcher-profile.ssconfig") =>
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

    private Task<string?> ShowOpenConfigDialogAsync() =>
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
