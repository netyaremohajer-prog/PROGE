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
- دیتابیس قدیمی: ابتدا migrations/0002_agent_and_settings.sql، سپس migrations/0003_atomic_queue_leases.sql، migrations/0004_sync_tombstones.sql و در پایان migrations/0005_full_nsia_form.sql را هرکدام فقط یک‌بار اجرا کنید.
- برای دیتابیس فعلی، migration جدید فرم کامل NSIA را با دستور زیر اجرا کنید:

```powershell
npx wrangler@latest d1 execute proge-applicants --remote --file=web/migrations/0005_full_nsia_form.sql
```

پس از اجرای migrationها، Worker را Deploy کنید.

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
- `GET /api/agent/sync?offset=0` فهرست پرونده‌ها را در صفحه‌های ۲۰۰۰تایی و شناسه حذف‌شده‌ها را برمی‌گرداند؛ Agent همه صفحه‌ها را دریافت می‌کند.
- `POST /api/agent/sync` تغییرات و tombstoneها را در دسته‌های حداکثر ۲۰۰۰تایی ثبت می‌کند. به‌روزرسانی همگام‌سازی، Lease فعال Agent دیگر را بازنویسی نمی‌کند.
- `GET /api/agent/settings` و `PUT /api/agent/settings` تنظیمات زمان مشهد و فاصله تلاش مجدد را با توکن Agent همگام می‌کنند.
- دسکتاپ پس از ذخیره توکن، heartbeat و همگام‌سازی را هر ۳۰ ثانیه اجرا می‌کند؛ دکمه همگام‌سازی دستی نیز وجود دارد.
- توکن Agent در دسکتاپ با Windows DPAPI برای حساب فعلی ویندوز رمزگذاری می‌شود.
- برای همگام‌سازی حذف‌ها، migration شماره 0004 الزامی است.

## صف ابری اتمیک
- POST /api/agent/claim با Bearer توکن Agent و بدنه شامل `agentId`، `leaseSeconds` و `availableApplicantIds` یک پرونده را اتمیک واگذار می‌کند. فهرست `availableApplicantIds` باید فقط شناسه پرونده‌هایی را شامل شود که فایل مدرک آن‌ها واقعاً روی همان رایانه Agent موجود است؛ این کنترل مانع واگذاری پرونده بدون پیوست محلی می‌شود.
- Lease بین ۶۰ تا ۹۰۰ ثانیه محدود است و پرونده منقضی‌شده قابل واگذاری مجدد خواهد بود. فقط پرونده‌هایی که `form_data.document_ready=true` دارند Claim می‌شوند؛ این مقدار پس از پیوست فایل در دسکتاپ ثبت می‌شود.
- POST /api/agent/renew با agentId و applicantId، Lease پرونده مالک را تمدید می‌کند.
- PATCH /api/agent/applicants/{id} با agentId فقط توسط Agent مالک پذیرفته می‌شود.
- برای آزادسازی، وضعیت «در انتظار»؛ برای پایان کار وضعیت‌هایی مانند «موفق»، «نیازمند کد»، «خطا» یا «متوقف» ارسال کنید.

## فرم کامل NSIA
فیلدهای فرم مرجع `NSIA Application.html` در دسکتاپ و پنل وب ثبت می‌شوند و در ستون `form_data` به شکل JSON همگام‌سازی می‌شوند. برای دیتابیس موجود migration شماره 0005 الزامی است. فایل مدرک در نسخه فعلی فقط در پوشه محلی `LocalAppData\\PROGE\\attachments` نگهداری می‌شود و به پنل وب منتقل نمی‌شود.

## پایش و محدودیت‌های اتوماسیون
Agent وضعیت پردازش‌ها و پنجره‌های قابل مشاهده چهار مرورگر را پایش می‌کند و heartbeat را هر ۳۰ ثانیه می‌فرستد؛ پایش محلی هر ۵ ثانیه تازه می‌شود. Claim صف اتمیک و تمدید Lease پیاده‌سازی شده است. پرکردن/ارسال فرم زنده NSIA و پایش نوبت‌های قابل رزرو هنوز به نشانی صفحه زنده، فرم جاری و مجوز رسمی تعامل نیاز دارد؛ HTML مخزن یک snapshot دارای CSRF قدیمی و action با HTTP است و برای ارسال مستقیم قابل اتکا نیست. هیچ CAPTCHA، OTP یا کنترل امنیتی دور زده نمی‌شود.
