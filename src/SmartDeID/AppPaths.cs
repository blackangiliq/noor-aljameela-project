namespace SmartDeID;

/// <summary>
/// أماكن المجلدات المهمة. البرنامج يبحث عن مجلد المشروع (الذي فيه SmartDeID.sln)
/// صعوداً من مكان ملف exe، لذلك يعمل من Visual Studio أو من سطر الأوامر بدون إعدادات.
/// </summary>
public static class AppPaths
{
    public static readonly string Root = FindRoot();

    public static string Models => Path.Combine(Root, "models");
    public static string Tessdata => Path.Combine(Root, "models", "tessdata");
    public static string Samples => Path.Combine(Root, "samples");
    public static string TestData => Path.Combine(Root, "testdata");
    public static string Results => Path.Combine(Root, "results");
    public static string DocsImages => Path.Combine(Root, "docs", "images");

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SmartDeID.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return AppContext.BaseDirectory; // نسخة منشورة: المجلدات بجانب ملف exe
    }
}
