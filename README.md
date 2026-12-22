# PROGE — IVSF Auto

سامانه مدیریت متقاضیان و صف نوبت‌گیری IVSF، شامل برنامه ویندوزی و پنل وب.

## وضعیت مخزن

- سورس برنامه ویندوزی فعلاً در `IVSFAuto-starter.zip` نگهداری می‌شود.
- پنل وب در پوشه `web/` قرار دارد.
- گردش‌کار GitHub Actions برای ساخت نسخه Windows x64 اضافه شده است.
- موفقیت Build و کارکرد واقعی اتوماسیون فقط پس از اجرای موفق CI و تست روی سامانه مقصد قابل تأیید است.

## پیش‌نیاز ویندوز

- Windows 10/11 x64
- .NET SDK 10
- PowerShell 5.1 یا جدیدتر

## ساخت برنامه

در PowerShell، از پوشه اصلی مخزن:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\build.ps1
```

یا به‌صورت دستی:

```powershell
Expand-Archive .\IVSFAuto-starter.zip -DestinationPath .\.build\source -Force
$project = Get-ChildItem .\.build\source -Recurse -Filter *.csproj | Select-Object -First 1
dotnet restore $project.FullName
dotnet build $project.FullName -c Release
dotnet publish $project.FullName -c Release -r win-x64 --self-contained false -o .\artifacts\PROGE
```

## اجرای برنامه

پس از Build:

```powershell
.\run.ps1
```

یا فایل EXE ساخته‌شده در `artifacts\PROGE` را اجرا کنید.

## ساخت خودکار در GitHub

از مسیر Actions، گردش‌کار **Windows build** را اجرا کنید. پس از موفقیت، خروجی `PROGE-Windows-x64` به‌عنوان Artifact قابل دریافت خواهد بود.

## خطای قبلی Database.cs

اگر خطای `Path` یا `Directory` در `Services/Database.cs` دیده شد، فایل باید فضای نام زیر را داشته باشد:

```csharp
using System.IO;
```

این مورد در سورس اصلی ZIP باید اصلاح و سپس Build مجدداً اجرا شود؛ اسکریپت ساخت عمداً خطاهای کامپایل را پنهان نمی‌کند.

## نکات امنیتی و عملیاتی

- رمز مدیریت و توکن Agent را داخل کد، مخزن یا فایل‌های قابل انتشار قرار ندهید؛ آن‌ها را در Cloudflare Secrets نگهداری و در صورت افشای قبلی تعویض کنید.
- کد پیامکی و کپچا باید توسط اپراتور وارد شود.
- اجرای نوبت‌گیری فقط در چارچوب مجوز سامانه مقصد و با رعایت محدودیت‌های آن انجام شود.
- پیش از استفاده عملیاتی، پشتیبان‌گیری دیتابیس، تست صف، تست هم‌زمانی و تست بازیابی خطا الزامی است.
