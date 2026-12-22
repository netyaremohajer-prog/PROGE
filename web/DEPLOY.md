# راه‌اندازی پنل وب PROGE

## سرویس
- Worker: proge-web
- URL: https://proge-web.proge-portal.workers.dev/
- D1 binding: DB

## Secrets
در Cloudflare Worker > Settings > Variables and Secrets این دو Secret را تعریف کنید:
- APP_PASSWORD: رمز ورود مدیر پنل
- AGENT_TOKEN: توکن محرمانه Agent ویندوزی

این مقادیر را در GitHub یا فایل عمومی قرار ندهید.

## دیتابیس
- دیتابیس تازه: محتوای schema.sql را یک‌بار اجرا کنید؛ migration جداگانه لازم نیست.
- دیتابیس قدیمی: ابتدا migrations/0002_agent_and_settings.sql و سپس migrations/0003_atomic_queue_leases.sql را هرکدام فقط یک‌بار اجرا کنید.
- پس از اجرای migrationها، Worker را Deploy کنید.

## آزمون سریع
1. آدرس Worker را باز کنید و با APP_PASSWORD وارد شوید.
2. یک پرونده آزمایشی با داده غیرواقعی بسازید.
3. نمایش آن در داشبورد و صف را بررسی کنید.
4. پرونده آزمایشی را حذف کنید.

## صف ابری اتمیک
- POST /api/agent/claim با Bearer توکن Agent و بدنه {"agentId":"desktop-main","leaseSeconds":180} یک پرونده را اتمیک به Agent واگذار می‌کند.
- Lease بین ۶۰ تا ۹۰۰ ثانیه محدود است و پرونده منقضی‌شده قابل واگذاری مجدد خواهد بود.
- PATCH /api/agent/applicants/{id} با agentId فقط توسط Agent مالک پذیرفته می‌شود.
- برای آزادسازی، وضعیت «در انتظار»؛ برای پایان کار وضعیت‌هایی مانند «موفق»، «نیازمند کد»، «خطا» یا «متوقف» ارسال کنید.

## محدودیت فعلی
API واگذاری اتمیک آماده است، اما Agent ویندوزی هنوز چرخه دریافت، تمدید Lease، همگام‌سازی پرونده‌ها و پردازش مرورگر را اجرا نمی‌کند. این API به‌تنهایی نوبت‌گیری خودکار یا اتصال واقعی فرم مقصد ایجاد نمی‌کند. کپچا، پیامک و مجوزهای سامانه مقصد باید رعایت شوند.
