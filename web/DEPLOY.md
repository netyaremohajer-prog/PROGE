# راه‌اندازی پنل وب PROGE

## سرویس‌ها
- Worker: `proge-web`
- D1 binding: `DB`
- R2 binding: `DOCUMENTS` (برای بارگذاری مدرک از پنل وب)

## Secretها
در Cloudflare Worker > Settings > Variables and Secrets این دو مقدار را به‌صورت Secret تعریف کنید:
- `APP_PASSWORD`: رمز مدیر پنل
- `AGENT_TOKEN`: توکن محرمانه Agent ویندوزی

این مقادیر را در GitHub یا فایل عمومی قرار ندهید. از رمز طولانی و تصادفی استفاده کنید.

## دیتابیس D1
برای دیتابیس تازه، `web/schema.sql` را یک‌بار اجرا کنید.

برای دیتابیس قدیمی، migrationهای زیر را به ترتیب و فقط یک‌بار اجرا کنید:
1. `0002_agent_and_settings.sql`
2. `0003_atomic_queue_leases.sql`
3. `0004_sync_tombstones.sql`
4. `0005_full_nsia_form.sql`
5. `0006_auth_rate_limits.sql`
6. `0007_applicant_documents.sql`

نمونه اجرا از ریشه مخزن:
```powershell
npx wrangler@latest d1 execute proge-applicants --remote --file=web/migrations/0006_auth_rate_limits.sql
npx wrangler@latest d1 execute proge-applicants --remote --file=web/migrations/0007_applicant_documents.sql
```
اگر migrationهای قبلی اجرا نشده‌اند، همه را به ترتیب بالا اجرا کنید.

وضعیت حساب Cloudflare متصل به این پروژه در ۲۲ دسامبر ۲۰۲۶: migrationهای `0006` و `0007` اجرا و وجود جدول‌های `auth_rate_limits` و `applicant_documents` تأیید شده است. در همان دیتابیس دوباره نیازی به اجرای این دو فایل نیست؛ برای دیتابیس جدید یا جداگانه طبق فهرست بالا اجرا کنید.

## فضای خصوصی مدارک R2
**وضعیت حساب متصل در ۲۲ دسامبر ۲۰۲۶:** بررسی API حساب نشان داد R2 هنوز فعال نشده و درخواست فهرست bucketها خطای 10042 («Please enable R2 through the Cloudflare Dashboard») می‌دهد. Worker زنده نیز binding به نام `DOCUMENTS` ندارد. در نتیجه، تا فعال‌سازی R2 و ساخت bucket، آپلود مدارک وب و انتقال مدارک محلی Agent به فضای ابری با پاسخ 503/غیرفعال می‌ماند؛ ذخیره و پردازش محلی دسکتاپ مستقل از R2 کار می‌کند. در همان بررسی، تعداد پرونده‌ها و رکوردهای پیوست D1 هر دو صفر بود.

ابتدا در Cloudflare Dashboard، محصول R2 را برای حساب فعال کنید؛ اگر R2 فعال نباشد، ساخت bucket از API/CLI با خطای فعال‌سازی متوقف می‌شود. سپس از ریشه مخزن:
```powershell
npx wrangler@latest r2 bucket create proge-documents
```
Worker از binding خصوصی `DOCUMENTS` استفاده می‌کند و لینک عمومی برای مدارک تولید نمی‌کند. سقف بارگذاری ۱۰ مگابایت و فرمت‌های مجاز PDF/JPG/PNG است. هنگام جایگزینی یا حذف پرونده، شیء قبلی R2 نیز پاک می‌شود. دسکتاپ پس از فعال‌شدن binding، فایل‌های پیوست محلی را با توکن Agent به R2 می‌فرستد و مدرک‌های ابری را با توکن Agent دریافت و با DPAPI در پوشه محلی ذخیره می‌کند. Claim فقط پرونده دارای رکورد واقعی در `applicant_documents` را واگذار می‌کند؛ پرچم `document_ready` به‌تنهایی کافی نیست.

## همگام‌سازی زمان‌بندی
پنل وب و برنامه ویندوزی سه مقدار مشترک دارند: زمان شروع مشهد، زمان شروع زاهدان و فاصله تلاش مجدد. پنل مدیر از `GET/PUT /api/settings` با `APP_PASSWORD` استفاده می‌کند؛ Agent دسکتاپ از `GET/PUT /api/agent/settings` با `AGENT_TOKEN` استفاده می‌کند. این دو مسیر احراز هویت از هم جدا هستند. Agent تنظیمات را هر ۳۰ ثانیه همراه heartbeat و همگام‌سازی پرونده‌ها بررسی می‌کند.

## وضعیت استقرار فعلی
Worker زنده `proge-web` در زمان بررسی فقط binding دیتابیس `DB` داشت؛ Secretهای `APP_PASSWORD` و `AGENT_TOKEN` برای سرویس فعال بودند. اصلاحات شاخه `fix/proge-complete-production-2026-12` هنوز روی Worker زنده منتشر نشده‌اند. برای انتشار آن‌ها ابتدا CI را موفق کنید، سپس پس از فعال‌سازی R2 و ساخت bucket، Worker را از همین شاخه/نسخه ادغام‌شده Deploy و binding `DOCUMENTS` را بررسی کنید.

## Deploy
از ریشه مخزن:
```powershell
npx wrangler@latest login
npx wrangler@latest deploy --config web/wrangler.toml
npx wrangler@latest secret put APP_PASSWORD --config web/wrangler.toml
npx wrangler@latest secret put AGENT_TOKEN --config web/wrangler.toml
```
برای هر فرمان Secret، مقدار محرمانه را در prompt وارد کنید؛ آن را داخل فایل یا Git ننویسید.

## صفحه‌بندی و همگام‌سازی
- `GET /api/applicants?limit=100&offset=0&q=...` صفحه‌بندی پنل وب را فراهم می‌کند.
- `GET /api/agent/sync?limit=1000&offset=0&deletedOffset=0` صفحه‌های متقاضیان و حذف‌ها را جداگانه برمی‌گرداند.
- `POST /api/agent/sync` حداکثر ۲۰۰۰ متقاضی و ۲۰۰۰ حذف در هر بسته می‌پذیرد؛ Agent بسته‌ها را قطعه‌قطعه می‌فرستد. به‌روزرسانی همگام‌سازی مالکیت Lease فعال را بازنویسی نمی‌کند و حذف پرونده دارای Lease فعال را به پاسخ 409 تبدیل می‌کند.
- `GET /api/agent/health` اعلام می‌کند binding خصوصی مدارک فعال است یا نه.
- `PUT /api/agent/applicants/{id}/document` بارگذاری باینری PDF/JPG/PNG را از Agent با Bearer توکن انجام می‌دهد؛ نام فایل پاک‌سازی و امضای واقعی فایل بررسی می‌شود.
- تمدید و تکمیل Lease فقط تا پیش از انقضای مالکیت معتبر است؛ شناسه Agent برای هر نصب دسکتاپ یکتا و پایدار است.
- Lease منقضی‌شده به «نیازمند بررسی» منتقل می‌شود و خودکار دوباره ارسال نمی‌شود؛ اپراتور پس از بررسی نتیجه NSIA می‌تواند پرونده را به «در انتظار» برگرداند. این رفتار از تکرار ناخواسته ارسال پس از Crash/قطع ارتباط جلوگیری می‌کند.
- ورودهای ناموفق با کلید هش‌شده IP شمارش می‌شوند؛ پس از ۸ تلاش ناموفق در ۱۵ دقیقه، دسترسی همان IP برای ۱۵ دقیقه محدود می‌شود.
- همه APIها نیازمند Bearer token هستند و پاسخ‌ها `no-store` هستند.
- مقایسه Bearer token با Web Crypto به‌صورت زمان‌ثابت انجام می‌شود؛ Worker Logs با نمونه‌گیری ۱۰٪ و Traces با ۵٪ فعال‌اند. میزان مصرف/هزینه Observability را در داشبورد Cloudflare کنترل کنید.

## پیوست مدرک
در فرم پنل وب فایل PDF/JPG/PNG انتخاب کنید. ابتدا پرونده در D1 ساخته/به‌روزرسانی و سپس فایل به R2 خصوصی ارسال می‌شود. اگر بارگذاری فایل خطا داد، پیام خطا را بررسی و فایل را دوباره بارگذاری کنید. تا زمانی که Agent فایل را دریافت و `document_ready` را همگام نکرده، پرونده از Claim خودکار صف ابری انتخاب نمی‌شود.

## آزمایش
1. با داده غیرواقعی وارد پنل شوید.
2. یک پرونده آزمایشی بسازید و یک فایل نمونه PDF/JPG/PNG زیر ۱۰ مگابایت پیوست کنید.
3. از صفحه‌بندی، جست‌وجو و بارگذاری مدرک اطمینان حاصل کنید.
4. Agent ویندوزی را با Worker URL و AGENT_TOKEN راه‌اندازی کنید؛ سلامت `/api/agent/health`، بارگذاری و دریافت مدرک و نمایش `document_ready` را بررسی کنید. یک پیوست محلی دسکتاپ نیز بسازید و مطمئن شوید به R2 منتقل می‌شود.
5. سپس پرونده آزمایشی را حذف کنید.

## محدودیت‌های مهم
- این Worker پنل و صف ابری است؛ خود Worker نمی‌تواند مرورگر ویندوز را روشن نگه دارد یا CAPTCHA را تکمیل کند.
- پایش زنده NSIA در Agent محلی اجرا می‌شود و فقط وقتی رایانه روشن و برنامه باز است (یا از Startup ویندوز اجرا شده) کار می‌کند.
- CAPTCHA و هر مرحله امنیتی فقط توسط اپراتور انجام می‌شود.
- هیچ شماره تأیید یا رزرو واقعی تا وقتی پاسخ موفق واقعی NSIA دریافت و در صفحه قابل مشاهده نباشد، نباید ساخته یا فرض شود.
