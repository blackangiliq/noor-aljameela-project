using System.Drawing;

namespace SmartDeID;

/// <summary>
/// جسم واحد تم اكتشافه في الصورة: وجه، لوحة سيارة، رقم حساس، شخص، سيارة ...
/// One detected object (what it is + where it is + how sure the model is).
/// </summary>
public class Detection
{
    public string Label { get; set; } = "";   // اسم الفئة مثل: face, license_plate, id_number, person
    public float Confidence { get; set; }      // نسبة الثقة من 0 إلى 1
    public RectangleF Box { get; set; }        // المستطيل الذي يحيط بالجسم (بالبكسل)
    public string Source { get; set; } = "";  // اسم النموذج الذي اكتشفه

    public override string ToString() => $"{Label} {Confidence:P0}";
}

/// <summary>أسماء الفئات الحساسة التي نخفيها.</summary>
public static class Labels
{
    public const string Face = "face";
    public const string Plate = "license_plate";
    public const string Number = "id_number";
    public const string Person = "person";
}
