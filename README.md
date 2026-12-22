# PROGE — IVSF Workspace

نسخه ویندوزی در مسیر `desktop/` با WPF و .NET 10 ساخته می‌شود. فایل ZIP قدیمی در فرایند Build استفاده نمی‌شود.

## اجرای سریع در Windows 10/11 x64

1. مخزن را از GitHub دریافت کنید.
2. .NET 10 SDK را نصب کنید.
3. PowerShell را در پوشه اصلی پروژه باز کنید.
4. فرمان‌های زیر را اجرا کنید:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\build.ps1
.\run.ps1
```

یا با یک فرمان:

```powershell
.\build.ps1 -Run
```

### فرمان‌های دستی

```powershell
dotnet restore .\desktop\PROGE.Desktop.csproj
dotnet build .\desktop\PROGE.Desktop.csproj -c Release --no-restore
dotnet publish .\desktop\PROGE.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o .\artifacts\PROGE
.\artifacts\PROGE\PROGE.exe
```

خروجی مستقل: `artifacts\PROGE\PROGE.exe` (برای اجرای خروجی Publish روی ویندوز مقصد نیازی به نصب Runtime دات‌نت نیست).

## قابلیت‌های نسخه فعلی ویندوز

- ثبت مستقیم متقاضی برای مشهد و زاهدان
- یادداشت مستقل هر پرونده
- جست‌وجو در نام، شماره تماس و یادداشت
- ویرایش و حذف پرونده
- ورود مستقیم فایل XLSX (کاربرگ اول) و CSV خروجی Excel، خروجی CSV و جلوگیری پایه از ثبت تکراری نام/شماره
- صف FIFO محلی و انتخاب پرونده بعدی پس از تأیید اپراتور
- بازکردن Edge، Firefox، Chrome و Opera در پنجره‌های جداگانه و تلاش برای چیدمان چهارناحیه‌ای روی نمایشگر اصلی
- ارسال heartbeat به Worker پس از واردکردن AGENT_TOKEN
- ذخیره اتمیک فایل داده و نگهداری نسخه خراب برای بازیابی

## پنل وب

- Worker: https://proge-web.proge-portal.workers.dev/
- کد رابط: `web/index.html`
- API: `web/worker.js`
- ساختار D1: `web/schema.sql`
- راهنمای استقرار: `web/DEPLOY.md`

ورود پنل با Secret به نام `APP_PASSWORD` و ارتباط Agent با Secret به نام `AGENT_TOKEN` انجام می‌شود. این مقادیر را در مخزن یا فایل عمومی قرار ندهید.

## Build خودکار

GitHub Actions با Push یا Pull Request روی `main` پروژه را Restore، Build و Publish می‌کند و Artifact ویندوز x64 می‌سازد. نتیجه و فایل خروجی در بخش Actions مخزن در دسترس است.

## وضعیت شفاف قابلیت‌ها

این نسخه ابزار مدیریت پرونده و صف محلی است؛ هنوز موتور پردازش کامل و یکپارچه ابری نیست. Heartbeat برقرار است، Claim اتمیک صف ابری در API اضافه شده، اما Agent ویندوزی هنوز چرخه Claim/تمدید Lease/همگام‌سازی را اجرا نمی‌کند؛ همگام‌سازی دوطرفه، زمان‌بندی واقعی مشهد/زاهدان و اجرای خودکار فرم مقصد نیز تکمیل نشده‌اند. ورود XLSX از کاربرگ اول فایل و CSV با جداکننده ویرگول یا نقطه‌ویرگول پشتیبانی می‌شود؛ ماکروها، فرمول‌های بدون مقدار ذخیره‌شده و چند کاربرگ پردازش نمی‌شوند. ثبت نهایی در سامانه مقصد، کپچا و پیامک نباید بدون مجوز یا دور زدن کنترل‌های سامانه انجام شود.

## حریم خصوصی و نگهداری

اطلاعات محلی در `%LOCALAPPDATA%\PROGE\data.json` ذخیره می‌شود. این فایل را در اختیار دیگران قرار ندهید و از آن نسخه پشتیبان امن تهیه کنید. توکن Agent فقط در حافظه همان اجرای برنامه باقی می‌ماند.
