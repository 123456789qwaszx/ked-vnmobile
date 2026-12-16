using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Km.Ui.Views;

/// <summary>
/// 기기의 파일 고르기와 내보내기. 도메인은 파일의 경로를 받는데 기기는 고른 것의 내용만 준다 —
/// 그래서 고른 것을 앱의 임시 자리에 옮겨 적고 그 경로를 준다. 시험은 이 둘을 바꿔 끼운다.
/// </summary>
public static class DeviceFiles
{
    /// <summary>꾸러미 파일(.kedpack)을 고른다. 고르지 않았으면 빈 목록.</summary>
    public static Func<Visual, Task<IReadOnlyList<string>>> PickPackages { get; set; } = PickPackagesAsync;

    /// <summary>앱 안의 파일 하나를 기기의 다른 자리에 내보낸다. 내보냈으면 true.</summary>
    public static Func<Visual, string, string, Task<bool>> Save { get; set; } = SaveAsync;

    static async Task<IReadOnlyList<string>> PickPackagesAsync(Visual from)
    {
        if (TopLevel.GetTopLevel(from)?.StorageProvider is not { CanOpen: true } provider) return [];
        // 꾸러미는 기기가 아는 종류가 아니다. 종류로 거르면 고를 수 없어서 모든 파일을 보이고 이름으로 가른다.
        var picked = await provider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = true, Title = "꾸러미 파일(.kedpack) 고르기", FileTypeFilter = [FilePickerFileTypes.All] });
        if (picked.Count == 0) return [];
        var folder = Path.Combine(Path.GetTempPath(), "intake", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var paths = new List<string>();
        foreach (var file in picked)
        {
            var path = Path.Combine(folder, Path.GetFileName(file.Name));
            await using (var input = await file.OpenReadAsync())
            await using (var output = File.Create(path))
                await input.CopyToAsync(output);
            paths.Add(path);
            file.Dispose();
        }
        return paths;
    }

    static async Task<bool> SaveAsync(Visual from, string suggestedName, string sourcePath)
    {
        if (TopLevel.GetTopLevel(from)?.StorageProvider is not { CanSave: true } provider) return false;
        var target = await provider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = suggestedName, Title = "내보낼 자리" });
        if (target is null) return false;
        await using (var input = File.OpenRead(sourcePath))
        await using (var output = await target.OpenWriteAsync())
            await input.CopyToAsync(output);
        target.Dispose();
        return true;
    }
}
