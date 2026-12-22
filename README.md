# PROGE — IVSF Auto

نسخه جدید برنامه ویندوزی در مسیر `desktop/` از صفر ساخته شده است؛ ZIP خراب قبلی در Build استفاده نمی‌شود.

## برنامه ویندوزی

پیش‌نیاز: Windows 10/11 x64 و .NET 10 SDK.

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

خروجی مستقل: `artifacts\PROGE\PROGE.exe`.

## پنل وب مستقرشده

آدرس Worker: https://proge-web.proge-portal.workers.dev/

پنل پنج بخش دارد: داشبورد، متقاضیان، صف، پایش و تنظیمات. اطلاعات روی Cloudflare D1 نگهداری می‌شود. در صفحه متقاضیان می‌توان CSV سازگار با Excel را وارد و CSV خروجی گرفت.

## Cloudflare
- Worker: `proge-web`
- D1: `proge-applicants`
- D1 binding: `DB`
- Worker secrets: `APP_PASSWORD` و `AGENT_TOKEN`
- Schema: `web/schema.sql`
- مهاجرت دیتابیس قدیمی: `web/migrations/0002_agent_and_settings.sql`

مقادیر secret را داخل مخزن قرار ندهید. برای ورود پنل، رمز `APP_PASSWORD` لازم است. برای اتصال Agent ویندوزی، توکن `AGENT_TOKEN` لازم است.

## وضعیت عملکرد (شفاف)
- برنامه ویندوزی فعلی: مدیریت محلی متقاضی، یادداشت، صف FIFO با انتخاب خودکار پرونده بعدی، تنظیمات، بازکردن مرورگرها و ارسال heartbeat به Worker پس از واردکردن AGENT_TOKEN.
- پنل وب: CRUD متقاضی، صف مبتنی بر وضعیت، CSV import/export، تنظیمات و مشاهده آخرین heartbeat.
- Worker و D1 روی Cloudflare مستقرند و ستون `updated_at` دیتابیس با API هماهنگ شده است.
- heartbeat Agent ویندوزی به Worker وصل شده است؛ URL ذخیره می‌شود اما AGENT_TOKEN برای امنیت فقط در حافظه همان اجرای برنامه می‌ماند و پس از راه‌اندازی مجدد باید دوباره وارد شود. دریافت و اجرای خودکار صف ابری هنوز پیاده نشده است.
- ورود مستقیم فایل XLSX در این نسخه پیاده نشده؛ فایل CSV خروجی Excel پشتیبانی می‌شود.
- زمان‌بندی مشهد، اجرای فوری زاهدان، مختصات مستقل چهار پنجره و پرکردن فرم واقعی IVSF هنوز نیازمند Agent و تست تعاملی با سامانه مقصد است.
- کپچا و پیامک دستی می‌مانند. برنامه نباید محدودیت‌های سامانه مقصد را دور بزند.

## CI
GitHub Actions با هر push روی main، پروژه WPF را Restore/Build/Publish می‌کند و Artifact ویندوز x64 می‌سازد. گردش‌کار همچنین نحو Worker را بررسی می‌کند.
