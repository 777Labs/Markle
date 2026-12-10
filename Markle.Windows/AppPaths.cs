namespace Markle.Windows;

/// <summary>
/// 777Labs 標準規約に基づくアプリケーションデータ保存パスを管理するヘルパー。
/// </summary>
internal static class AppPaths
{
    public const string BrandName = "777Labs";
    public const string AppName = "Markle";

    private static string LocalAppDataRoot
    {
        get
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return string.IsNullOrWhiteSpace(local) ? Path.GetTempPath() : local;
        }
    }

    /// <summary>
    /// ユーザー設定・履歴を保存するフォルダ (%LocalAppData%\777Labs\Markle\)。
    /// </summary>
    public static string UserDataDirectory => Path.Combine(LocalAppDataRoot, BrandName, AppName);

    /// <summary>
    /// 設定ファイルの完全パス (window.json)。
    /// </summary>
    public static string SettingsFilePath => Path.Combine(UserDataDirectory, "window.json");

    /// <summary>
    /// 旧パスの設定ファイル (%LocalAppData%\Markle\window.json) が存在する場合に
    /// 新パスへ安全に引き継ぎを行い、使用すべき設定ファイルパスを返す。
    /// </summary>
    public static string GetSettingsPathWithMigration()
    {
        try
        {
            Directory.CreateDirectory(UserDataDirectory);
        }
        catch
        {
            // フォールバックとして一時ディレクトリを使用
            var fallbackDir = Path.Combine(Path.GetTempPath(), BrandName, AppName);
            Directory.CreateDirectory(fallbackDir);
            return Path.Combine(fallbackDir, "window.json");
        }

        var targetPath = SettingsFilePath;
        if (!File.Exists(targetPath))
        {
            var legacyPath = Path.Combine(LocalAppDataRoot, AppName, "window.json");
            if (File.Exists(legacyPath))
            {
                try
                {
                    File.Copy(legacyPath, targetPath, overwrite: false);
                }
                catch
                {
                    // コピー失敗時は新規作成に委ねる
                }
            }
        }

        return targetPath;
    }
}
