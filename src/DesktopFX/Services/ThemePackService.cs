using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using DesktopFX.Models;

namespace DesktopFX.Services;

/// <summary>
/// 主题包(.dfxpack / .zip):settings.json + particles/*.png
/// </summary>
public static class ThemePackService
{
    public static void Export(string path, AppSettings settings)
    {
        SettingsStore.Save(settings);

        // 主题包不携带天气 Key 等本机隐私信息
        var exportSettings = new AppSettings();
        exportSettings.CopyFrom(settings);

        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
        ZipArchiveEntry settingsEntry = zip.CreateEntry("settings.json");
        using (var writer = new StreamWriter(settingsEntry.Open(), new UTF8Encoding(false)))
        {
            writer.Write(SettingsStore.ToJson(exportSettings));
        }

        string folder = SpriteStore.Folder;
        if (Directory.Exists(folder))
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*.png"))
            {
                zip.CreateEntryFromFile(file, "particles/" + Path.GetFileName(file));
            }
        }
    }

    public static bool Import(string path, SpriteStore sprites, out AppSettings? imported, out string error)
    {
        imported = null;
        error = string.Empty;

        try
        {
            using ZipArchive zip = ZipFile.OpenRead(path);

            ZipArchiveEntry? settingsEntry = zip.GetEntry("settings.json");
            if (settingsEntry != null)
            {
                using var reader = new StreamReader(settingsEntry.Open(), Encoding.UTF8);
                imported = SettingsStore.FromJson(reader.ReadToEnd());
            }

            Directory.CreateDirectory(SpriteStore.Folder);

            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                string name = entry.FullName.Replace('\\', '/');
                if (!name.StartsWith("particles/", StringComparison.OrdinalIgnoreCase)) continue;

                // 只取文件名,防止 zip 路径穿越
                string fileName = Path.GetFileName(name);
                if (string.IsNullOrWhiteSpace(fileName)) continue;
                if (!fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;

                string target = Path.Combine(SpriteStore.Folder, fileName);
                entry.ExtractToFile(target, overwrite: true);
            }

            sprites.Reload();
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
