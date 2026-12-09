using System.Globalization;

namespace SmartDeID;

/// <summary>
/// نقطة بداية البرنامج.
///   بدون أي إضافات         ← يفتح الواجهة الرسومية (الاستخدام الطبيعي)
///   --make-cards مجلد عدد  ← يصنع بطاقات تجريبية لاختبار الأرقام الحساسة
///   --evaluate 0.35        ← تقييم بدون واجهة عند حد ثقة معين
///   --make-docs            ← يصنع صور التوثيق تلقائياً
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Directory.CreateDirectory(AppPaths.Results);

        if (args.Length >= 3 && args[0] == "--make-cards")
            TestCardGenerator.Generate(args[1], int.Parse(args[2]));
        else if (args.Length >= 2 && args[0] == "--evaluate")
            DocsMaker.Evaluate(float.Parse(args[1], CultureInfo.InvariantCulture));
        else if (args.Length >= 1 && args[0] == "--make-docs")
            DocsMaker.Run();
        else
            Application.Run(new MainForm());
    }
}
