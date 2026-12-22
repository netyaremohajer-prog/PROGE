using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PROGE;

public static class ReceiptExporter
{
    public static string Export(Applicant applicant, string rootDirectory)
    {
        if (applicant is null) throw new ArgumentNullException(nameof(applicant));
        var safeName = string.Concat(applicant.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "Applicant";
        var folder = Path.Combine(rootDirectory, $"{safeName}_{applicant.Id:N}");
        Directory.CreateDirectory(folder);

        var data = applicant.FormData ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string Get(string key) => data.TryGetValue(key, out var value) ? value ?? "" : "";
        var record = new
        {
            applicant.Id, applicant.Name, applicant.Phone, applicant.NationalId, applicant.City,
            applicant.Note, applicant.Status, applicant.CreatedAt, applicant.UpdatedAt,
            FormData = data,
            DocumentFile = string.IsNullOrWhiteSpace(applicant.DocumentPath) ? "" : Path.GetFileName(applicant.DocumentPath),
            GeneratedAt = DateTimeOffset.Now,
            ReceiptKind = "رسید داخلی PROGE؛ تأییدیه رسمی سامانه نیست"
        };
        File.WriteAllText(Path.Combine(folder, "applicant.json"),
            JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true }),
            new UTF8Encoding(true));

        var documentCopy = "";
        if (!string.IsNullOrWhiteSpace(applicant.DocumentPath) && File.Exists(applicant.DocumentPath))
        {
            var ext = Path.GetExtension(applicant.DocumentPath);
            documentCopy = "document" + (string.IsNullOrWhiteSpace(ext) ? ".bin" : ext);
            File.Copy(applicant.DocumentPath, Path.Combine(folder, documentCopy), true);
        }

        var svg = BuildLetterheadSvg();
        File.WriteAllText(Path.Combine(folder, "letterhead.svg"), svg, new UTF8Encoding(false));
        var html = BuildHtml(applicant, Get, documentCopy);
        File.WriteAllText(Path.Combine(folder, "receipt.html"), html, new UTF8Encoding(true));
        SaveJpeg(applicant, Get, Path.Combine(folder, "receipt.jpg"));
        return folder;
    }

    private static string BuildHtml(Applicant a, Func<string, string> get, string documentCopy)
    {
        static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
        var rows = new (string Label, string Value)[]
        {
            ("نام", get("name")), ("تخلص", get("surname")), ("نام پدر", get("fathers_name")),
            ("نام پدربزرگ", get("grandfathers_name")), ("نام مادر", get("mothers_name")),
            ("تاریخ تولد", get("date_of_birth")), ("جنسیت", get("gender")), ("شغل", get("occupation")),
            ("دین", get("religion")), ("محل تولد", string.Join("، ", new[]{get("country"),get("province"),get("city")}.Where(x=>!string.IsNullOrWhiteSpace(x)))),
            ("مدت اقامت خارج", get("duration_of_residence_abroad")), ("آخرین ورود", get("last_return_date_to_afghanistan")),
            ("محل سکونت", get("current_residenced")), ("اعضای خانواده", get("Ch_names")),
            ("وضعیت تأهل", get("marital_status")), ("زبان مادری", get("mother_tongue")), ("قوم", get("thumbprint")),
            ("تلفن", a.Phone), ("ایمیل", get("email_address")), ("آدرس", get("post_address")),
            ("شهر ثبت‌نام", a.City), ("نوع مدرک", get("team_detail")), ("شماره مدرک", get("foreign_document_number")),
            ("یادداشت", a.Note), ("وضعیت داخلی", a.Status)
        };
        var body = string.Join(Environment.NewLine, rows.Select(x => $"<tr><th>{E(x.Label)}</th><td>{E(x.Value)}</td></tr>"));
        var document = string.IsNullOrWhiteSpace(documentCopy) ? "پیوست نشده" : E(documentCopy);
        return $@"<!doctype html><html lang=""fa"" dir=""rtl""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1""><title>رسید داخلی PROGE - {E(a.Name)}</title>
<style>
@page{{size:A4;margin:12mm}}*{{box-sizing:border-box}}body{{margin:0;background:#f4f6fb;color:#17233b;font-family:Tahoma,'Segoe UI',sans-serif}}
.sheet{{width:210mm;min-height:297mm;margin:20px auto;background:white;position:relative;overflow:hidden;box-shadow:0 8px 32px #14243a20}}
.head{{height:42mm;position:relative;border-bottom:4px solid #2510e8;padding:12mm 14mm 5mm}}
.brand{{position:absolute;left:14mm;top:4mm;width:25mm;height:25mm;border-radius:50%;background:#050505;color:#fff;display:grid;place-items:center;text-align:center;font-size:9px;line-height:1.8}}
.title{{text-align:center;font-size:22px;font-weight:800;margin-top:0}}
.meta{{position:absolute;right:90mm;top:10mm;color:#4c16bd;font-size:16px;font-weight:bold;line-height:2}}
.content{{padding:12mm 14mm 25mm}}.notice{{background:#fff7e6;border:1px solid #e9c46a;color:#805500;border-radius:8px;padding:10px 14px;margin-bottom:12px;font-size:12px}}
table{{width:100%;border-collapse:collapse;font-size:12px}}th,td{{border:1px solid #dce2ec;padding:8px;text-align:right;vertical-align:top}}th{{width:28%;background:#f0f3fa;color:#33415d}}.foot{{position:absolute;bottom:0;right:0;left:0;height:20mm;background:#2100ee;color:white;padding:4mm 8mm;font-size:20px;font-weight:bold;text-align:center}}
.stamp{{position:absolute;bottom:13mm;left:12mm;border:2px solid #2711aa;color:#2711aa;padding:8px;font-weight:bold;background:white;z-index:2}}
@media print{{body{{background:white}}.sheet{{margin:0;box-shadow:none;width:auto;min-height:270mm}}}}
</style></head><body><main class=""sheet""><header class=""head""><div class=""brand"">قابل پیگیری<br>از سامانه<br>PROGE</div><div class=""title"">برگه رسید پرونده</div><div class=""meta"">شماره پیگیری: {E(a.Id.ToString("N")[..12])}<br>به نام: {E(a.Name)}</div></header>
<section class=""content""><div class=""notice"">رسید داخلی نرم‌افزار PROGE — این برگه جایگزین تأییدیه رسمی یا برگه نوبت سامانه NSIA نیست.</div><table>{body}</table><p>فایل مدرک پیوست: {document}</p><p>زمان تولید: {E(DateTimeOffset.Now.ToString("yyyy/MM/dd HH:mm:ss"))}</p></section>
<div class=""stamp"">نسخه داخلی<br>PROGE</div><footer class=""foot"">دفتر خدماتی نوبت‌گیری تثبیت هویت ویژه</footer></main></body></html>";
    }

    private static void SaveJpeg(Applicant a, Func<string, string> get, string path)
    {
        const int width = 1600, height = 2260;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            var blue = new SolidColorBrush(Color.FromRgb(36, 12, 230));
            var purple = new SolidColorBrush(Color.FromRgb(76, 22, 189));
            dc.DrawEllipse(Brushes.Black, null, new Point(125, 110), 75, 75);
            DrawText(dc, "قابل پیگیری\nاز سامانه\nPROGE", 22, Brushes.White, new Point(55, 65), 140, TextAlignment.Center);
            DrawText(dc, "برگه رسید پرونده", 48, Brushes.Black, new Point(530, 35), 540, TextAlignment.Center);
            DrawText(dc, "شماره پیگیری: " + a.Id.ToString("N")[..12] + "\nبه نام: " + a.Name, 32, purple, new Point(950, 55), 580, TextAlignment.Right);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(245, 247, 252)), null, new Rect(65, 250, 1470, 1850));
            DrawText(dc, "رسید داخلی PROGE — این برگه تأییدیه رسمی سامانه NSIA نیست.", 27, new SolidColorBrush(Color.FromRgb(140, 85, 0)), new Point(100, 275), 1400, TextAlignment.Right);
            var rows = new (string, string)[]
            {
                ("نام و تخلص", get("name") + " " + get("surname")), ("نام پدر", get("fathers_name")),
                ("نام پدربزرگ", get("grandfathers_name")), ("نام مادر", get("mothers_name")),
                ("تاریخ تولد", get("date_of_birth")), ("جنسیت", get("gender")), ("شغل", get("occupation")),
                ("دین", get("religion")), ("محل تولد", get("country") + "، " + get("province") + "، " + get("city")),
                ("مدت اقامت خارج", get("duration_of_residence_abroad")), ("آخرین ورود", get("last_return_date_to_afghanistan")),
                ("محل سکونت", get("current_residenced")), ("تعداد اعضای خانواده", get("Number_of_children")),
                ("نام اعضای خانواده", get("Ch_names")), ("وضعیت تأهل", get("marital_status")),
                ("زبان مادری", get("mother_tongue")), ("قوم", get("thumbprint")), ("شماره تماس", a.Phone),
                ("ایمیل", get("email_address")), ("آدرس پستی", get("post_address")), ("شهر ثبت‌نام", a.City),
                ("نوع مدرک", get("team_detail")), ("شماره مدرک", get("foreign_document_number")),
                ("وضعیت پرونده", a.Status), ("یادداشت", a.Note)
            };
            var y = 345d;
            foreach (var row in rows)
            {
                dc.DrawRectangle(Brushes.White, new Pen(new SolidColorBrush(Color.FromRgb(215, 222, 235)), 1), new Rect(100, y, 1400, 64));
                DrawText(dc, row.Item1, 23, Brushes.DarkSlateGray, new Point(1120, y + 12), 350, TextAlignment.Right);
                DrawText(dc, string.IsNullOrWhiteSpace(row.Item2) ? "—" : row.Item2, 22, Brushes.Black, new Point(120, y + 12), 950, TextAlignment.Right);
                y += 66;
            }
            DrawText(dc, "تاریخ تولید: " + DateTimeOffset.Now.ToString("yyyy/MM/dd HH:mm:ss"), 22, Brushes.Black, new Point(100, 2050), 1400, TextAlignment.Right);
            dc.DrawRectangle(blue, null, new Rect(0, 2150, width, 110));
            DrawText(dc, "دفتر خدماتی نوبت‌گیری تثبیت هویت ویژه", 43, Brushes.White, new Point(80, 2172), 1440, TextAlignment.Center);
            dc.DrawRectangle(Brushes.White, new Pen(purple, 5), new Rect(55, 2020, 210, 115));
            DrawText(dc, "نسخه داخلی\nPROGE", 24, purple, new Point(65, 2035), 190, TextAlignment.Center);
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new JpegBitmapEncoder { QualityLevel = 90 };
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static void DrawText(DrawingContext dc, string text, double size, Brush brush, Point origin, double maxWidth, TextAlignment alignment)
    {
        var formatted = new FormattedText(text, CultureInfo.GetCultureInfo("fa-IR"), FlowDirection.RightToLeft,
            new Typeface("Tahoma"), size, brush, 1.0)
        {
            MaxTextWidth = maxWidth,
            TextAlignment = alignment,
            MaxTextHeight = 300
        };
        dc.DrawText(formatted, origin);
    }

    private static string BuildLetterheadSvg() => @"<svg xmlns=""http://www.w3.org/2000/svg"" width=""1600"" height=""2260"" viewBox=""0 0 1600 2260"">
<rect width=""1600"" height=""2260"" fill=""white""/><circle cx=""125"" cy=""110"" r=""75"" fill=""#050505""/>
<g fill=""white"" font-family=""Tahoma"" font-size=""22"" text-anchor=""middle""><text x=""125"" y=""90"">قابل پیگیری</text><text x=""125"" y=""120"">از سامانه</text><text x=""125"" y=""150"" fill=""#19a34a"">PROGE</text></g>
<text x=""800"" y=""85"" font-family=""Tahoma"" font-size=""48"" text-anchor=""middle"" font-weight=""bold"">برگه رسید پرونده</text>
<text x=""1530"" y=""70"" font-family=""Tahoma"" font-size=""32"" text-anchor=""end"" fill=""#4c16bd"">شماره پیگیری: ....................</text>
<rect x=""0"" y=""2150"" width=""1600"" height=""110"" fill=""#2400ed""/><text x=""1520"" y=""2220"" fill=""white"" font-family=""Tahoma"" font-size=""42"" text-anchor=""end"">دفتر خدماتی نوبت‌گیری تثبیت هویت ویژه</text></svg>";
}
