using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PROGE;

public static class ReceiptExporter
{
    private const int Width = 2048;
    private const int Height = 1443;
    private static readonly UTF8Encoding Utf8Bom = new(true);

    public static string Export(Applicant applicant, string rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(applicant);
        if (string.IsNullOrWhiteSpace(rootDirectory))
            throw new ArgumentException("مسیر بایگانی رسید مشخص نشده است.", nameof(rootDirectory));

        var safeName = SafeFolderName(applicant.Name);
        var folder = Path.Combine(rootDirectory, $"{safeName}_{applicant.Id:N}");
        var staging = folder + ".tmp-" + Guid.NewGuid().ToString("N");
        var backup = folder + ".bak-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(rootDirectory);
        Directory.CreateDirectory(staging);

        try
        {
            var data = applicant.FormData ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string Get(string key) => data.TryGetValue(key, out var value) ? value ?? "" : "";
            var generatedAt = DateTimeOffset.Now;
            var documentCopy = "";

            if (!string.IsNullOrWhiteSpace(applicant.DocumentPath))
            {
                if (!File.Exists(applicant.DocumentPath))
                    throw new FileNotFoundException("فایل مدرک متقاضی پیدا نشد؛ رسید برای جلوگیری از بایگانی ناقص ساخته نشد.", applicant.DocumentPath);
                var encryptedAtRest = applicant.DocumentPath.EndsWith(".dpapi", StringComparison.OrdinalIgnoreCase);
                var originalName = encryptedAtRest ? Path.GetFileNameWithoutExtension(applicant.DocumentPath) : applicant.DocumentPath;
                var extension = Path.GetExtension(originalName);
                if (extension.Length > 12 || extension.Any(c => !char.IsLetterOrDigit(c) && c != '.'))
                    extension = ".bin";
                documentCopy = "document" + (string.IsNullOrWhiteSpace(extension) ? ".bin" : extension);
                var destination = Path.Combine(staging, documentCopy);
                if (encryptedAtRest)
                {
                    var cipher = File.ReadAllBytes(applicant.DocumentPath);
                    var plain = ProtectedData.Unprotect(cipher, Encoding.UTF8.GetBytes("PROGE:attachment:v1"), DataProtectionScope.CurrentUser);
                    File.WriteAllBytes(destination, plain);
                }
                else File.Copy(applicant.DocumentPath, destination, false);
            }

            var record = new
            {
                SchemaVersion = 2,
                applicant.Id, applicant.Name, applicant.Phone, applicant.NationalId, applicant.City,
                applicant.Note, applicant.Status, applicant.CreatedAt, applicant.UpdatedAt,
                FormData = data,
                DocumentFile = documentCopy,
                GeneratedAt = generatedAt,
                ReceiptKind = "رسید داخلی PROGE؛ تأییدیه رسمی سامانه NSIA نیست"
            };
            File.WriteAllText(Path.Combine(staging, "applicant.json"),
                JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true }),
                Utf8Bom);
            File.WriteAllText(Path.Combine(staging, "letterhead.svg"), BuildLetterheadSvg(applicant, Get), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(staging, "receipt.html"),
                BuildHtml(applicant, Get, documentCopy, generatedAt), Utf8Bom);
            SaveJpeg(applicant, Get, Path.Combine(staging, "receipt.jpg"), generatedAt);

            if (Directory.Exists(folder))
                Directory.Move(folder, backup);
            try
            {
                Directory.Move(staging, folder);
                if (Directory.Exists(backup)) { try { Directory.Delete(backup, true); } catch { /* Keep the backup if cleanup is temporarily blocked. */ } }
            }
            catch
            {
                if (!Directory.Exists(folder) && Directory.Exists(backup))
                    Directory.Move(backup, folder);
                throw;
            }
            return folder;
        }
        catch
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            throw;
        }
    }

    private static string SafeFolderName(string? value)
    {
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var safe = new string((value ?? "").Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray())
            .Trim().TrimEnd('.');
        if (string.IsNullOrWhiteSpace(safe)) safe = "متقاضی";
        if (safe.Length > 60) safe = safe[..60].Trim();
        var reserved = new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
        if (reserved.Contains(safe, StringComparer.OrdinalIgnoreCase)) safe = "_" + safe;
        return safe;
    }

    private static (string Label, string Value)[] Rows(Applicant a, Func<string, string> get) =>
    [
        ("نام", get("name")), ("تخلص", get("surname")), ("نام پدر", get("fathers_name")),
        ("نام پدربزرگ", get("grandfathers_name")), ("نام مادر", get("mothers_name")),
        ("تاریخ تولد", get("date_of_birth")), ("جنسیت", get("gender")), ("شغل", get("occupation")),
        ("دین", get("religion")), ("محل تولد", string.Join("، ", new[]{get("country"),get("province"),get("city")}.Where(x=>!string.IsNullOrWhiteSpace(x)))),
        ("مدت اقامت خارج", get("duration_of_residence_abroad")), ("آخرین ورود", get("last_return_date_to_afghanistan")),
        ("محل سکونت", get("current_residenced")), ("تعداد اعضای خانواده", get("Number_of_children")),
        ("نام اعضای خانواده", get("Ch_names")), ("وضعیت تأهل", get("marital_status")),
        ("زبان مادری", get("mother_tongue")), ("قوم", get("thumbprint")), ("تلفن", a.Phone),
        ("شماره تأیید NSIA", get("nsia_confirmation_number")),
        ("ایمیل", get("email_address")), ("آدرس", get("post_address")), ("شهر ثبت‌نام", a.City),
        ("نوع مدرک", get("team_detail")), ("شماره مدرک", get("foreign_document_number")),
        ("یادداشت", a.Note), ("وضعیت پرونده", a.Status)
    ];

    private static string BuildHtml(Applicant a, Func<string, string> get, string documentCopy, DateTimeOffset generatedAt)
    {
        static string E(string? value) => WebUtility.HtmlEncode(value ?? "");
        var rows = Rows(a, get);
        var body = string.Join("", rows.Select(x =>
            $"<div class=\"item\"><span class=\"label\">{E(x.Label)}</span><span class=\"value\">{E(string.IsNullOrWhiteSpace(x.Value) ? "—" : x.Value)}</span></div>"));
        var doc = string.IsNullOrWhiteSpace(documentCopy) ? "پیوست نشده" : documentCopy;
        var tracking = a.Id.ToString("N")[..12].ToUpperInvariant();
        var confirmation = get("nsia_confirmation_number");
        var confirmed = a.Status == "نوبت ثبت شد" && !string.IsNullOrWhiteSpace(confirmation);
        var followup = confirmed ? "شماره پیگیری NSIA: " + confirmation : "شناسه پرونده PROGE: " + tracking;
        var secondLine = confirmed ? "به نام متقاضی: " + a.Name + " | نوبت ثبت شد" : "به نام متقاضی: " + a.Name + " | تأیید رسمی هنوز ثبت نشده";
        var approvalLabel = confirmed ? "تأیید شده" : "تأیید نشده";
        return $@"<!doctype html>
<html lang=""fa"" dir=""rtl""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1"">
<title>برگه رسید پرونده - {E(a.Name)}</title>
<style>
@page{{size:A4 landscape;margin:0}}*{{box-sizing:border-box}}html,body{{margin:0;padding:0;background:#fff;color:#161616;font-family:Tahoma,'Segoe UI',sans-serif}}
.sheet{{width:297mm;height:210mm;margin:0 auto;position:relative;background:#fff;overflow:hidden}}
.header{{height:37mm;position:relative}}
.logo{{position:absolute;left:4mm;top:2.5mm;width:24mm;height:24mm;border-radius:50%;background:#050505;color:#fff;text-align:center;padding-top:5mm;font-size:8pt;line-height:1.55}}
.logo b{{color:#18a34a}}.title{{position:absolute;top:4mm;left:40%;width:25%;text-align:center;font-size:19pt;font-weight:bold}}
.meta{{position:absolute;right:8mm;top:4mm;color:#5514c8;font-size:15pt;font-weight:bold;line-height:1.8;text-align:right}}
.body{{position:absolute;top:39mm;right:8mm;left:8mm;bottom:24mm;padding:4mm 5mm 2mm;border-top:1px solid #eee}}
.notice{{font-size:9pt;color:#6b4c00;background:#fff8e6;border:1px solid #ead8a5;padding:2mm 3mm;margin-bottom:3mm}}
.grid{{display:grid;grid-template-columns:1fr 1fr;gap:1.4mm 4mm}}
.item{{min-height:8mm;border-bottom:1px solid #e5e5e5;display:flex;align-items:center;gap:3mm;padding:1mm 2mm;font-size:9pt}}
.label{{font-weight:bold;min-width:30mm;color:#333}}.value{{flex:1;overflow-wrap:anywhere}}
.stamp{{position:absolute;left:8mm;bottom:20mm;width:27mm;height:25mm;border:2px solid #2613a5;color:#2613a5;text-align:center;padding-top:2mm;font-weight:bold;line-height:1.5;background:#fff}}
.doc{{position:absolute;right:10mm;bottom:21mm;font-size:8pt;color:#555}}
.footer{{position:absolute;right:0;left:0;bottom:0;height:18mm;background:#2100ef;color:white;display:flex;align-items:center;justify-content:center;font-size:23pt;font-weight:bold;white-space:nowrap}}
@media screen{{body{{background:#eceff4;padding:16px}}.sheet{{box-shadow:0 4px 24px #0002}}}}
</style></head><body><main class=""sheet"">
<header class=""header""><div class=""logo"">قابل پیگیری<br>از سامانه<br><b>{E(approvalLabel)}</b></div>
<div class=""title"">برگه تأیید نوبت</div>
<div class=""meta"">{E(followup)}<br>{E(secondLine)}</div></header>
<section class=""body""><div class=""notice"">رسید بایگانی داخلی PROGE است؛ تا زمانی که شماره و پاسخ تأیید واقعی سامانه ثبت نشده، این برگه تأییدیه رسمی NSIA محسوب نمی‌شود.</div>
<div class=""grid"">{body}</div></section>
<div class=""stamp"">دفتر خدمات اینترنتی<br>نسخه بایگانی<br>PROGE</div>
<div class=""doc"">مدرک پیوست: {E(doc)}　 |　 تاریخ تولید: {E(generatedAt.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture))}</div>
<footer class=""footer"">دفتر خدماتی نوبت‌گیری تثبیت هویت ویژه</footer></main></body></html>";
    }

    private static void SaveJpeg(Applicant a, Func<string, string> get, string path, DateTimeOffset generatedAt)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, Width, Height));
            var blue = new SolidColorBrush(Color.FromRgb(33, 0, 239));
            var purple = new SolidColorBrush(Color.FromRgb(85, 20, 200));
            dc.DrawEllipse(Brushes.Black, null, new Point(105, 95), 82, 82);
            var tracking = a.Id.ToString("N")[..12].ToUpperInvariant();
            var confirmation = get("nsia_confirmation_number");
            var confirmed = a.Status == "نوبت ثبت شد" && !string.IsNullOrWhiteSpace(confirmation);
            DrawText(dc, "قابل پیگیری\nاز سامانه", 21, Brushes.White, new Point(35, 45), 140, TextAlignment.Center);
            DrawText(dc, confirmed ? "تأیید شده" : "تأیید نشده", 21,
                confirmed ? new SolidColorBrush(Color.FromRgb(24, 163, 74)) : Brushes.White,
                new Point(35, 112), 140, TextAlignment.Center);
            DrawText(dc, "برگه تأیید نوبت", 48, Brushes.Black, new Point(730, 35), 590, TextAlignment.Center);
            DrawText(dc, $"{(confirmed ? "شماره پیگیری NSIA: " + confirmation : "شناسه پرونده PROGE: " + tracking)}\nبه نام متقاضی: {a.Name}{(confirmed ? " | نوبت ثبت شد" : " | تأیید رسمی ثبت نشده")}", 31, purple, new Point(1050, 40), 930, TextAlignment.Right);
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(235, 235, 235)), 2), new Point(70, 260), new Point(1978, 260));
            DrawText(dc, "رسید بایگانی داخلی PROGE است؛ تأییدیه رسمی سامانه NSIA نیست مگر شماره تأیید واقعی ثبت شده باشد.", 22,
                new SolidColorBrush(Color.FromRgb(110, 75, 0)), new Point(90, 280), 1860, TextAlignment.Right);

            var rows = Rows(a, get);
            var colWidth = 900d;
            var rowHeight = 62d;
            for (var i = 0; i < rows.Length; i++)
            {
                var column = i % 2;
                var row = i / 2;
                var x = column == 0 ? 1050d : 90d;
                var y = 340 + row * rowHeight;
                dc.DrawRectangle(Brushes.White, new Pen(new SolidColorBrush(Color.FromRgb(225, 228, 235)), 1),
                    new Rect(x, y, colWidth, 61));
                DrawText(dc, rows[i].Label, 17, Brushes.DarkSlateGray, new Point(x + 650, y + 6), 220, TextAlignment.Right, 50);
                var value = string.IsNullOrWhiteSpace(rows[i].Value) ? "—" : rows[i].Value;
                DrawText(dc, value, 17, Brushes.Black, new Point(x + 15, y + 6), 620, TextAlignment.Right, 50);
            }

            dc.DrawRectangle(Brushes.White, new Pen(purple, 5), new Rect(45, 1225, 245, 145));
            DrawText(dc, "دفتر خدمات اینترنتی\nنسخه بایگانی\nPROGE", 22, purple, new Point(58, 1240), 220, TextAlignment.Center);
            DrawText(dc, $"مدرک پیوست: {(string.IsNullOrWhiteSpace(a.DocumentPath) ? "ندارد" : "در پوشه پرونده")}　 |　 تاریخ تولید: {generatedAt:yyyy/MM/dd HH:mm:ss}",
                18, Brushes.DimGray, new Point(330, 1285), 1640, TextAlignment.Right);
            dc.DrawRectangle(blue, null, new Rect(0, 1340, Width, 103));
            DrawText(dc, "دفتر خدماتی نوبت‌گیری تثبیت هویت ویژه", 43, Brushes.White, new Point(180, 1360), 1690, TextAlignment.Center);
        }
        var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new JpegBitmapEncoder { QualityLevel = 94 };
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static void DrawText(DrawingContext dc, string text, double size, Brush brush, Point origin, double maxWidth, TextAlignment alignment, double maxHeight = 180)
    {
        var formatted = new FormattedText(text, CultureInfo.GetCultureInfo("fa-IR"), FlowDirection.RightToLeft,
            new Typeface("Tahoma"), size, brush, 1.0)
        {
            MaxTextWidth = maxWidth,
            TextAlignment = alignment,
            MaxTextHeight = maxHeight
        };
        dc.DrawText(formatted, origin);
    }

    private static string BuildLetterheadSvg(Applicant applicant, Func<string, string> get)
    {
        var tracking = applicant.Id.ToString("N")[..12].ToUpperInvariant();
        var confirmation = get("nsia_confirmation_number");
        var confirmed = applicant.Status == "نوبت ثبت شد" && !string.IsNullOrWhiteSpace(confirmation);
        var firstLine = confirmed ? "شماره پیگیری NSIA: " + confirmation : "شناسه پرونده PROGE: " + tracking;
        var secondLine = confirmed ? "به نام متقاضی: " + applicant.Name + " | نوبت ثبت شد" : "به نام متقاضی: " + applicant.Name + " | تأیید رسمی ثبت نشده";
        var approval = confirmed ? "تأیید شده" : "تأیید نشده";
        return $@"<svg xmlns=""http://www.w3.org/2000/svg"" width=""2048"" height=""1443"" viewBox=""0 0 2048 1443"">
<rect width=""2048"" height=""1443"" fill=""white""/>
<circle cx=""105"" cy=""95"" r=""82"" fill=""#050505""/>
<g fill=""white"" font-family=""Tahoma,sans-serif"" font-size=""21"" text-anchor=""middle""><text x=""105"" y=""78"">قابل پیگیری</text><text x=""105"" y=""108"">از سامانه</text><text x=""105"" y=""138"" fill=""#18a34a"">{approval}</text></g>
<text x=""1024"" y=""82"" font-family=""Tahoma,sans-serif"" font-size=""48"" text-anchor=""middle"" font-weight=""bold"">برگه تأیید نوبت</text>
<text x=""1980"" y=""60"" font-family=""Tahoma,sans-serif"" font-size=""31"" text-anchor=""end"" fill=""#5514c8"">{System.Security.SecurityElement.Escape(firstLine)}</text>
<text x=""1980"" y=""112"" font-family=""Tahoma,sans-serif"" font-size=""31"" text-anchor=""end"" fill=""#5514c8"">{System.Security.SecurityElement.Escape(secondLine)}</text>
<rect x=""45"" y=""1225"" width=""245"" height=""145"" fill=""white"" stroke=""#2613a5"" stroke-width=""5""/>
<g fill=""#2613a5"" font-family=""Tahoma,sans-serif"" font-size=""22"" text-anchor=""middle""><text x=""168"" y=""1265"">دفتر خدمات اینترنتی</text><text x=""168"" y=""1300"">نسخه بایگانی</text><text x=""168"" y=""1335"">PROGE</text></g>
<rect x=""0"" y=""1340"" width=""2048"" height=""103"" fill=""#2100ef""/>
<text x=""1980"" y=""1405"" fill=""white"" font-family=""Tahoma,sans-serif"" font-size=""43"" text-anchor=""end"">دفتر خدماتی نوبت‌گیری تثبیت هویت ویژه</text>
</svg>";
    }
}