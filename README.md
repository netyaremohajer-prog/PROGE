# PROGE — IVSF Workspace

نسخه ویندوزی در مسیر desktop/ با WPF و .NET 10 ساخته می‌شود. ZIP قدیمی در فرایند Build استفاده نمی‌شود.

## اجرای سریع در Windows 10/11 x64

    Set-ExecutionPolicy -Scope Process Bypass
    .\build.ps1
    .\run.ps1

یا:

    .\build.ps1 -Run

## فرمان‌های دستی

    dotnet restore .\desktop\PROGE.Desktop.csproj
    dotnet build .\desktop\PROGE.Desktop.csproj -c Release --no-restore
    dotnet publish .\desktop\PROGE.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o .\artifacts\PROGE
    .\artifacts\PROGE\PROGE.exe

خروجی مستقل: artifacts\PROGE\PROGE.exe.

## قابلیت‌های نسخه فعلی ویندوز
- ثبت متقاضی مشهد و زاهدان، یادداشت پرونده، جست‌وجو، ویرایش و حذف
- ورود XLSX از کاربرگ اول و CSV، خروجی CSV و جلوگیری پایه از ثبت تکراری نام/شماره
- صف FIFO محلی و انتخاب پرونده بعدی پس از تأیید اپراتور
- بازکردن Edge، Firefox، Chrome و Opera در پنجره‌های جدا و چیدمان چهارناحیه‌ای روی نمایشگر اصلی
- پایش محلی پنجره‌های مرورگر هر ۵ ثانیه و ارسال وضعیت Agent به پنل هر ۳۰ ثانیه
- ارسال heartbeat و همگام‌سازی خودکار دوطرفه با Worker پس از تنظیم توکن Agent
- دریافت اتمیک پرونده از صف ابری، تمدید Lease و واگذاری پرونده بعدی پس از تأیید موفق اپراتور
- ذخیره اتمیک فایل داده و نگهداری نسخه خراب برای بازیابی

## پنل وب
- Worker: https://proge-web.proge-portal.workers.dev/
- رابط وب: web/index.html
- API: web/worker.js
- D1: web/schema.sql
- راهنمای استقرار: web/DEPLOY.md

برای دیتابیس تازه از web/schema.sql استفاده کنید. برای دیتابیس قدیمی، migrationهای 0002_agent_and_settings.sql، 0003_atomic_queue_leases.sql، 0004_sync_tombstones.sql و 0005_full_nsia_form.sql را به‌ترتیب اجرا کنید.

## Build خودکار
GitHub Actions با Push یا Pull Request روی main پروژه را Restore، Build و Publish می‌کند و Artifact ویندوز x64 می‌سازد.

## وضعیت شفاف
این نسخه مدیریت پرونده و صف محلی را انجام می‌دهد و پنل وب نیز مدیریت پرونده‌ها را دارد. Agent ویندوزی پس از تنظیم توکن، heartbeat و همگام‌سازی دوطرفه پرونده‌ها را هر ۳۰ ثانیه اجرا می‌کند؛ دکمه همگام‌سازی دستی نیز در تنظیمات وجود دارد. تعارض‌ها بر اساس UpdatedAt حل می‌شوند و حذف‌ها با tombstone میان دسکتاپ و وب منتقل می‌شوند. صف ابری Claim اتمیک با Lease و کنترل مالکیت دارد. فیلدهای فرم NSIA در دسکتاپ و وب تکمیل و FormData میان آن‌ها همگام می‌شود؛ پیوست فایل مدرک در این نسخه فقط روی همان رایانه ذخیره می‌شود و پرونده تا وقتی فایل در Agent محلی موجود و تأیید نشده باشد از صف ابری Claim نمی‌شود. تنظیمات ساعت و فاصله تلاش مجدد در پنل ذخیره می‌شوند اما زمان‌بندی واقعی رزرو شهرها و اجرای خودکار فرم مقصد هنوز فعال نیست؛ برای پیاده‌سازی پرکردن فرم به URL زنده و ساختار جاری صفحه نیاز است. هیچ کپچا، پیامک یا کنترل امنیتی سامانه مقصد دور زده نمی‌شود. XLSX فقط کاربرگ اول را می‌خواند؛ ماکروها، فرمول‌های بدون مقدار ذخیره‌شده و چندکاربرگی پردازش نمی‌شوند. هیچ کپچا، پیامک یا کنترل امنیتی سامانه مقصد دور زده نمی‌شود.

## حریم خصوصی
اطلاعات محلی در %LOCALAPPDATA%\PROGE\data.json ذخیره می‌شود. فایل را امن نگه دارید و نسخه پشتیبان تهیه کنید. توکن Agent در فایل عمومی پروژه ذخیره نمی‌شود.
