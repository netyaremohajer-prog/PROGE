# PROGE — IVSF Auto

نسخه جدید برنامه ویندوزی از نو در مسیر `desktop/` ساخته شده و دیگر به ZIP خراب قبلی وابسته نیست.

## امکانات نسخه فعلی
- داشبورد آمار متقاضیان، صف و نوبت‌های ثبت‌شده
- افزودن متقاضی با شهر مشهد/زاهدان و یادداشت پرونده
- صف متوالی، جلوگیری از ورود تکراری یک پرونده به صف، تأیید دستی ثبت موفق
- اجرای مرورگرهای نصب‌شده Edge، Firefox، Chrome و Opera در پنجره‌های مستقل
- تنظیم ساعت هدف مشهد و فاصله تلاش مجدد (تنظیم ذخیره می‌شود)
- ذخیره اطلاعات محلی در `%LocalAppData%\PROGE\data.json`
- رابط فارسی راست‌به‌چپ و طراحی WPF

## ساخت و اجرا در Windows 10/11

نیازمند .NET 10 SDK:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\build.ps1
.\run.ps1
```

دستورهای دستی:

```powershell
dotnet restore .\desktop\PROGE.Desktop.csproj
dotnet build .\desktop\PROGE.Desktop.csproj -c Release
dotnet run --project .\desktop\PROGE.Desktop.csproj
```

خروجی مستقل ویندوز در `artifacts\PROGE\PROGE.exe` قرار می‌گیرد.

## ساخت خودکار GitHub

در Actions گردش‌کار **Windows build** با هر push اجرا می‌شود. پس از موفقیت، Artifact با نام `PROGE-Windows-x64` را از اجرای سبز دریافت کنید.

## شفافیت عملکرد
این نسخه یک پایه ویندوزی تازه و قابل Build است. ورود Excel، همگام‌سازی زنده Cloudflare، مختصات و مدیریت اندازه پنجره‌ها، پایش واقعی مرورگرها، زمان‌بندی فعال و اتصال فرم واقعی IVSF هنوز به پیاده‌سازی و آزمون جداگانه نیاز دارند. کپچا و پیامک دستی می‌مانند و ثبت موفق نوبت با تأیید اپراتور است. ZIP قبلی استفاده نمی‌شود.
