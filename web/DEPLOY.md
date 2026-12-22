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
- دیتابیس قدیمی: ابتدا migrations/0002_agent_and_settings.sql و سپس migrations/0003_atomic_queue_leases.sql و migrations/0004_sync_tombstones.sql را هرکدام فقط یک‌بار اجرا کنید.
- پس از اجرای migrationها، Worker را Deploy کنید.

## Deploy از پوشه اصلی مخزن
پس از نصب Node.js، از ریشه مخزن اجرا کنید:

```powershell
npx wrangler@latest login
npx wrangler@latest deploy --config web/wrangler.toml
```

فایل `web/wrangler.toml` اتصال D1 را تعریف می‌کند. Secretهای `APP_PASSWORD` و `AGENT_TOKEN` را در تنظیمات Worker نگه دارید؛ آن‌ها را در فایل پیکربندی یا Git قرار ندهید. اگر Secretها هنوز تنظیم نشده‌اند، در Cloudflare Dashboard > Workers > proge-web > Settings > Variables and Secrets تعریفشان کنید.

## آزمون سریع
1. آدرس Worker را باز کنید و با APP_PASSWORD وارد شوید.
2. یک پرونده آزمایشی با داده غیرواقعی بسازید.
3. نمایش آن در داشبورد و صف را بررسی کنید.
4. پرونده آزمایشی را حذف کنید.

## همگام‌سازی دسکتاپ و وب
- `GET /api/agent/sync` فهرست پرونده‌ها و شناسه حذف‌شده‌ها را برمی‌گرداند.
- `POST /api/agent/sync` پرونده‌ها را با مقایسه `updated_at` ثبت/به‌روزرسانی می‌کند و حذف‌های محلی را به‌صورت tombstone منتشر می‌کند.
- دسکتاپ پس از ذخیره توکن، هر ۳۰ ثانیه همگام‌سازی می‌کند؛ دکمه دستی هم وجود دارد.
- برای همگام‌سازی حذف‌ها، migration شماره 0004 الزامی است.

## صف ابری اتمیک
- POST /api/agent/claim با Bearer توکن Agent و بدنه {"agentId":"desktop-main","leaseSeconds":180} یک پرونده را اتمیک به Agent واگذار می‌کند.
- Lease بین ۶۰ تا ۹۰۰ ثانیه محدود است و پرونده منقضی‌شده قابل واگذاری مجدد خواهد بود.
- POST /api/agent/renew با agentId و applicantId، Lease پرونده مالک را تمدید می‌کند.
- PATCH /api/agent/applicants/{id} با agentId فقط توسط Agent مالک پذیرفته می‌شود.
- برای آزادسازی، وضعیت «در انتظار»؛ برای پایان کار وضعیت‌هایی مانند «موفق»، «نیازمند کد»، «خطا» یا «متوقف» ارسال کنید.

## محدودیت فعلی
API واگذاری اتمیک آماده است، اما Agent ویندوزی همگام‌سازی دوطرفه پرونده‌ها را اجرا می‌کند؛ Agent ویندوزی Claim اتمیک و تمدید Lease را انجام می‌دهد و پس از تأیید موفق اپراتور پرونده بعدی را می‌گیرد؛ اما پرکردن و ارسال خودکار فرم مقصد هنوز پیاده‌سازی نشده است. این API به‌تنهایی نوبت‌گیری خودکار یا اتصال واقعی فرم مقصد ایجاد نمی‌کند. کپچا، پیامک و مجوزهای سامانه مقصد باید رعایت شوند.
