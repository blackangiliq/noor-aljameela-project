namespace SmartDeID;

/// <summary>
/// نماذج YOLO كبيرة (أكثر من 100 ميغابايت) ولا يقبلها GitHub داخل الكود،
/// لذلك وضعناها في صفحة Releases. عند أول تشغيل يحمّلها البرنامج تلقائياً إلى مجلد models.
/// </summary>
public static class ModelDownloader
{
    public const string ReleaseUrl =
        "https://github.com/blackangiliq/noor-aljameela-project/releases/download/models-v1/";

    public static bool AllModelsExist() =>
        AnonymizationPipeline.ModelFiles.All(f => File.Exists(Path.Combine(AppPaths.Models, f)));

    /// <param name="progress">يرسل (اسم الملف، النسبة المئوية) لتحديث شريط التقدم</param>
    public static async Task DownloadMissingAsync(IProgress<(string File, int Percent)> progress)
    {
        Directory.CreateDirectory(AppPaths.Models);
        using var http = new HttpClient { Timeout = TimeSpan.FromHours(1) };

        foreach (var file in AnonymizationPipeline.ModelFiles)
        {
            string target = Path.Combine(AppPaths.Models, file);
            if (File.Exists(target)) continue;

            using var response = await http.GetAsync(ReleaseUrl + file, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? -1;

            string temp = target + ".part";
            await using (var from = await response.Content.ReadAsStreamAsync())
            await using (var to = File.Create(temp))
            {
                var buffer = new byte[1 << 20];
                long done = 0;
                int read;
                while ((read = await from.ReadAsync(buffer)) > 0)
                {
                    await to.WriteAsync(buffer.AsMemory(0, read));
                    done += read;
                    if (total > 0) progress.Report((file, (int)(done * 100 / total)));
                }
            }
            File.Move(temp, target, overwrite: true);
        }
    }
}
