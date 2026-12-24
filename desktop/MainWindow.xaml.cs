using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Win32;
using System.Net.Http;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PROGE;

public sealed class Applicant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string NationalId { get; set; } = "";
    public string City { get; set; } = "مشهد";
    public string Note { get; set; } = "";
    public string Status { get; set; } = "جدید";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.MinValue;
    public Dictionary<string, string> FormData { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string DocumentPath { get; set; } = "";
    public string CloudDocumentKey { get; set; } = "";
    public bool CloudQueueEnabled { get; set; }
    public bool CloudDocumentUploadPending { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public int Attempts { get; set; }
}

public sealed class ReceiptArchiveEntry
{
    public string Name { get; set; } = "";
    public string ApplicantId { get; set; } = "";
    public string Folder { get; set; } = "";
    public DateTime ModifiedAt { get; set; }
}

public sealed class CloudApplicant
{
    public string Id { get; set; } = "";
    public string FullName { get; set; } = "";
    public string City { get; set; } = "مشهد";
    public string NationalId { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Status { get; set; } = "جدید";
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
    public string DocumentKey { get; set; } = "";
    public Dictionary<string, string> FormData { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class CloudSyncResponse
{
    public List<CloudApplicant> Items { get; set; } = [];
    public List<string> DeletedIds { get; set; } = [];
    public int? NextOffset { get; set; }
    public int? NextDeletedOffset { get; set; }
}

public sealed class BrowserWindowLayout
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; } = 960;
    public int Height { get; set; } = 540;
}

public sealed class Store
{
    public List<Applicant> Applicants { get; set; } = [];
    public List<string> DeletedApplicantIds { get; set; } = [];
    public string Schedule { get; set; } = "08:00";
    public string ScheduleZahedan { get; set; } = "08:00";
    public bool ZahedanImmediate { get; set; } = true;
    public bool MonitoringEnabled { get; set; }
    public int RetryMinutes { get; set; } = 3;
    public bool AutoQueue { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public string WorkerUrl { get; set; } = "https://proge-web.proge-portal.workers.dev";
    public BrowserWindowLayout EdgeWindow { get; set; } = new() { X = 0, Y = 0, Width = 960, Height = 540 };
    public BrowserWindowLayout FirefoxWindow { get; set; } = new() { X = 960, Y = 0, Width = 960, Height = 540 };
    public BrowserWindowLayout ChromeWindow { get; set; } = new() { X = 0, Y = 540, Width = 960, Height = 540 };
    public BrowserWindowLayout OperaWindow { get; set; } = new() { X = 960, Y = 540, Width = 960, Height = 540 };
    public string AgentToken { get; set; } = "";
    public string AgentId { get; set; } = Guid.NewGuid().ToString("N");
    public string ActiveCloudClaimId { get; set; } = "";
    public DateTimeOffset SettingsUpdatedAt { get; set; } = DateTimeOffset.MinValue;
    public bool SettingsSyncPending { get; set; }
}

public partial class MainWindow : Window
{
    private readonly string _directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PROGE");
    private readonly string _legacyDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PROGE");
    private readonly string _file;
    private Store _store = new();
    private string _agentToken = "";
    private Guid? _editingId;
    private bool _syncing;
    private bool _claimingCloud;
    private bool _agentTickRunning;
    private DateTimeOffset _nextCloudClaimAttemptAt = DateTimeOffset.MinValue;
    private string? _activeCloudClaimId;
    private string _selectedDocumentPath = "";
    private bool _selectedDocumentChanged;
    private readonly DispatcherTimer _localMonitorTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _automationTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _automationBusy;
    private bool _browserInitialized;
    private Guid? _activeAutomationApplicantId;
    private Guid? _preparedApplicantId;
    private bool _resultHandled;
    private bool _submissionTriggered;
    private string? _activeDecryptedDocumentPath;
    private static readonly byte[] DocumentEntropy = Encoding.UTF8.GetBytes("PROGE:attachment:v1");
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly DispatcherTimer _agentTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly ObservableCollection<Applicant> _visibleApplicants = [];
    private readonly ObservableCollection<Applicant> _visibleQueue = [];
    private readonly ObservableCollection<ReceiptArchiveEntry> _visibleReceipts = [];
    private string ReceiptRoot => Path.Combine(_directory, "Receipts");

    public MainWindow()
    {
        InitializeComponent();
        CleanupStaleDecryptedDocuments();
        Closing += (_, _) => CleanupDecryptedDocument();
        _file = Path.Combine(_directory, "data.json");
        MigrateLegacyLocalData();
        LoadStore();
        _store.AgentId = string.IsNullOrWhiteSpace(_store.AgentId) ? Guid.NewGuid().ToString("N") : _store.AgentId;
        _activeCloudClaimId = string.IsNullOrWhiteSpace(_store.ActiveCloudClaimId) ? null : _store.ActiveCloudClaimId;
        _agentToken = _store.AgentToken ?? "";
        _store.EdgeWindow ??= new() { X = 0, Y = 0, Width = 960, Height = 540 };
        _store.FirefoxWindow ??= new() { X = 960, Y = 0, Width = 960, Height = 540 };
        _store.ChromeWindow ??= new() { X = 0, Y = 540, Width = 960, Height = 540 };
        _store.OperaWindow ??= new() { X = 960, Y = 540, Width = 960, Height = 540 };
        EdgeXInput.Text = _store.EdgeWindow.X.ToString(CultureInfo.InvariantCulture);
        EdgeYInput.Text = _store.EdgeWindow.Y.ToString(CultureInfo.InvariantCulture);
        EdgeWInput.Text = _store.EdgeWindow.Width.ToString(CultureInfo.InvariantCulture);
        EdgeHInput.Text = _store.EdgeWindow.Height.ToString(CultureInfo.InvariantCulture);
        FirefoxXInput.Text = _store.FirefoxWindow.X.ToString(CultureInfo.InvariantCulture);
        FirefoxYInput.Text = _store.FirefoxWindow.Y.ToString(CultureInfo.InvariantCulture);
        FirefoxWInput.Text = _store.FirefoxWindow.Width.ToString(CultureInfo.InvariantCulture);
        FirefoxHInput.Text = _store.FirefoxWindow.Height.ToString(CultureInfo.InvariantCulture);
        ChromeXInput.Text = _store.ChromeWindow.X.ToString(CultureInfo.InvariantCulture);
        ChromeYInput.Text = _store.ChromeWindow.Y.ToString(CultureInfo.InvariantCulture);
        ChromeWInput.Text = _store.ChromeWindow.Width.ToString(CultureInfo.InvariantCulture);
        ChromeHInput.Text = _store.ChromeWindow.Height.ToString(CultureInfo.InvariantCulture);
        OperaXInput.Text = _store.OperaWindow.X.ToString(CultureInfo.InvariantCulture);
        OperaYInput.Text = _store.OperaWindow.Y.ToString(CultureInfo.InvariantCulture);
        OperaWInput.Text = _store.OperaWindow.Width.ToString(CultureInfo.InvariantCulture);
        OperaHInput.Text = _store.OperaWindow.Height.ToString(CultureInfo.InvariantCulture);
        SaveStore();
        AgentTokenInput.Password = _agentToken;
        UpdateDocumentOptions();
        ApplicantsGrid.ItemsSource = _visibleApplicants;
        QueueGrid.ItemsSource = _visibleQueue;
        ReceiptGrid.ItemsSource = _visibleReceipts;
        ScheduleInput.Text = _store.Schedule;
        ScheduleZahedanInput.Text = _store.ScheduleZahedan;
        ZahedanImmediateCheck.IsChecked = _store.ZahedanImmediate;
        RetryInput.Text = _store.RetryMinutes.ToString(CultureInfo.InvariantCulture);
        AutoQueueCheck.IsChecked = _store.AutoQueue;
        StartWithWindowsCheck.IsChecked = _store.StartWithWindows;
        WorkerUrlInput.Text = _store.WorkerUrl;
        Refresh();
        RefreshReceiptList();
        _agentTimer.Tick += async (_, _) =>
        {
            if (_agentTickRunning) return;
            _agentTickRunning = true;
            try
            {
                await SendHeartbeatAsync();
                await RenewActiveLeaseAsync();
                await SyncCloudAsync(false);
            }
            finally { _agentTickRunning = false; }
        };
        _agentTimer.Start();
        _ = RecoverActiveCloudClaimAsync();
        _localMonitorTimer.Tick += (_, _) => UpdateLocalBrowserMonitor();
        _automationTimer.Tick += AutomationTimer_Tick;
        _automationTimer.Start();
        _localMonitorTimer.Start();
        if (_store.MonitoringEnabled) _ = RestoreMonitoringAfterStartupAsync();
        UpdateLocalBrowserMonitor();
    }

    private async Task RecoverActiveCloudClaimAsync()
    {
        if (!Guid.TryParse(_activeCloudClaimId, out var id)) return;
        var applicant = _store.Applicants.FirstOrDefault(x => x.Id == id);
        if (applicant is null || applicant.Status != "در صف")
        {
            if (applicant is not null)
                await MarkApplicantForReviewAsync(applicant, "برنامه پس از راه‌اندازی مجدد وضعیت امن پرونده ابری را تشخیص نداد؛ نتیجه باید در سامانه NSIA بررسی شود.");
            else
                await SetCloudClaimStatusAsync(id, "خطا");
            return;
        }
        await RenewActiveLeaseAsync();
        if (_activeCloudClaimId is not null && (string.IsNullOrWhiteSpace(applicant.DocumentPath) || !File.Exists(applicant.DocumentPath)))
            await MarkApplicantForReviewAsync(applicant, "فایل مدرک پرونده پس از راه‌اندازی مجدد در دسترس نیست.");
    }

    private async Task RestoreMonitoringAfterStartupAsync()
    {
        try
        {
            await EnsureAutomationBrowserAsync();
            AutomationStatus.Text = "پایش ذخیره‌شده پس از راه‌اندازی برنامه بازیابی شد.";
        }
        catch (Exception ex)
        {
            _store.MonitoringEnabled = false;
            SaveStore();
            AutomationStatus.Text = "بازیابی پایش پس از راه‌اندازی ناموفق بود؛ برای جلوگیری از صف ظاهراً فعال، پایش خاموش شد. مرورگر WebView2 را بررسی کنید: " + ex.Message;
        }
    }

    private void MigrateLegacyLocalData()
    {
        if (!Directory.Exists(_legacyDirectory)) return;
        try
        {
            Directory.CreateDirectory(_directory);
            foreach (var source in Directory.EnumerateFiles(_legacyDirectory, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(_legacyDirectory, source);
                if (Path.IsPathRooted(relative) || relative == ".."
                    || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;
                var destination = Path.Combine(_directory, relative);
                if (File.Exists(destination)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(source, destination, overwrite: false);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("انتقال امن اطلاعات قدیمی به پوشه محلی Documents کامل نشد. نسخه قبلی حذف نشده و حفظ شده است. برنامه مسیر قبلی را نیز برای بازیابی نگه می‌دارد.\n\nجزئیات: " + ex.Message,
                "انتقال اطلاعات محلی", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private bool TryGetMigratedLocalPath(string path, out string migratedPath)
    {
        migratedPath = path;
        try
        {
            var fullPath = Path.GetFullPath(path);
            var relative = Path.GetRelativePath(_legacyDirectory, fullPath);
            if (Path.IsPathRooted(relative) || relative == ".."
                || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return false;
            var candidate = Path.Combine(_directory, relative);
            if (!File.Exists(candidate)) return false;
            migratedPath = candidate;
            return true;
        }
        catch { return false; }
    }

    private void OpenLocalDataFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_directory);
            Process.Start(new ProcessStartInfo("explorer.exe", _directory) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show("بازکردن پوشه اطلاعات محلی ناموفق بود: " + ex.Message, "پوشه اطلاعات", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void LoadStore()
    {
        if (!File.Exists(_file)) return;
        try
        {
            var fileText = File.ReadAllText(_file);
            var needsEncryptionMigration = true;
            using (var envelope = JsonDocument.Parse(fileText))
            {
                if (envelope.RootElement.ValueKind == JsonValueKind.Object
                    && envelope.RootElement.TryGetProperty("Protected", out var protectedFlag)
                    && protectedFlag.ValueKind == JsonValueKind.True)
                {
                    needsEncryptionMigration = false;
                    var cipher = Convert.FromBase64String(envelope.RootElement.GetProperty("Payload").GetString() ?? "");
                    var plain = ProtectedData.Unprotect(cipher, Encoding.UTF8.GetBytes("PROGE:data.json:v1"), DataProtectionScope.CurrentUser);
                    fileText = Encoding.UTF8.GetString(plain);
                }
            }
            var loaded = JsonSerializer.Deserialize<Store>(fileText);
            if (loaded is not null) _store = loaded;
            _store.Applicants ??= [];
            _store.DeletedApplicantIds ??= [];
            _store.Schedule = string.IsNullOrWhiteSpace(_store.Schedule) ? "08:00" : _store.Schedule;
            _store.ScheduleZahedan = string.IsNullOrWhiteSpace(_store.ScheduleZahedan) ? "08:00" : _store.ScheduleZahedan;
            _store.WorkerUrl = string.IsNullOrWhiteSpace(_store.WorkerUrl) ? "https://proge-web.proge-portal.workers.dev" : _store.WorkerUrl;
            _store.AgentToken ??= "";
            _store.AgentId = string.IsNullOrWhiteSpace(_store.AgentId) ? Guid.NewGuid().ToString("N") : _store.AgentId;
            _store.ActiveCloudClaimId ??= "";
            var plaintextAttachments = new List<string>();
            foreach (var item in _store.Applicants)
            {
                item.Name ??= "";
                item.Phone ??= "";
                item.NationalId ??= "";
                item.Note ??= "";
                item.Status = string.IsNullOrWhiteSpace(item.Status) ? "جدید" : item.Status;
                item.City = item.City is "مشهد" or "زاهدان" ? item.City : "مشهد";
                item.DocumentPath ??= "";
                if (!string.IsNullOrWhiteSpace(item.DocumentPath)
                    && TryGetMigratedLocalPath(item.DocumentPath, out var migratedDocumentPath))
                    item.DocumentPath = migratedDocumentPath;
                item.CloudDocumentKey ??= "";
                if (string.IsNullOrWhiteSpace(item.CloudDocumentKey) && !string.IsNullOrWhiteSpace(item.DocumentPath) && File.Exists(item.DocumentPath))
                    item.CloudDocumentUploadPending = true;
                item.FormData ??= new(StringComparer.OrdinalIgnoreCase);
                if (item.Id == Guid.Empty) item.Id = Guid.NewGuid();
                if (item.CreatedAt == default) item.CreatedAt = DateTimeOffset.Now;
                if (item.UpdatedAt == default) item.UpdatedAt = item.CreatedAt;
                if (item.Status is "در حال پردازش" or "در انتظار CAPTCHA")
                {
                    item.Status = "نیازمند بررسی";
                    item.NextAttemptAt = null;
                    AppendApplicantNote(item, "برنامه هنگام ارسال/تأیید فرم بسته یا راه‌اندازی مجدد شد؛ نتیجه سامانه نامشخص است. برای جلوگیری از ثبت تکراری، پرونده به‌صورت خودکار ارسال مجدد نمی‌شود و ابتدا باید نتیجه در NSIA بررسی شود.");
                }
                if (!string.IsNullOrWhiteSpace(item.DocumentPath) && File.Exists(item.DocumentPath)
                    && !item.DocumentPath.EndsWith(".dpapi", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        var encryptedPath = item.DocumentPath + ".dpapi";
                        var protectedBytes = ProtectedData.Protect(File.ReadAllBytes(item.DocumentPath), DocumentEntropy, DataProtectionScope.CurrentUser);
                        File.WriteAllBytes(encryptedPath, protectedBytes);
                        plaintextAttachments.Add(item.DocumentPath);
                        item.DocumentPath = encryptedPath;
                        needsEncryptionMigration = true;
                    }
                    catch (Exception attachmentError)
                    {
                        AppendApplicantNote(item, "رمزگذاری خودکار فایل مدرک انجام نشد؛ فایل اصلی حفظ شد: " + attachmentError.Message);
                    }
                }
            }
            if (needsEncryptionMigration) SaveStore();
            foreach (var oldPath in plaintextAttachments)
            {
                try { if (File.Exists(oldPath)) File.Delete(oldPath); } catch { }
            }
        }
        catch (Exception ex)
        {
            try
            {
                var backup = _file + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(_file, backup, true);
                MessageBox.Show($"فایل اطلاعات قابل خواندن نبود. نسخه خراب برای بازیابی نگهداری شد:\n{backup}\n\nجزئیات: {ex.Message}", "بازیابی اطلاعات", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch { MessageBox.Show("فایل اطلاعات قابل خواندن نیست و تهیه نسخه پشتیبان نیز ناموفق بود. فایل اصلی را حذف نکنید.", "خطای اطلاعات", MessageBoxButton.OK, MessageBoxImage.Error); }
            _store = new();
        }
    }

    private void SaveStore()
    {
        Directory.CreateDirectory(_directory);
        var temp = _file + ".tmp";
        var json = JsonSerializer.Serialize(_store, new JsonSerializerOptions { WriteIndented = true });
        var cipher = ProtectedData.Protect(Encoding.UTF8.GetBytes(json), Encoding.UTF8.GetBytes("PROGE:data.json:v1"), DataProtectionScope.CurrentUser);
        var envelope = JsonSerializer.Serialize(new { Protected = true, Payload = Convert.ToBase64String(cipher) });
        File.WriteAllText(temp, envelope, new UTF8Encoding(false));
        File.Move(temp, _file, true);
    }

    private void Refresh()
    {
        var term = SearchInput?.Text.Trim() ?? "";
        var all = _store.Applicants.OrderBy(x => x.CreatedAt).ToList();
        _visibleApplicants.Clear();
        foreach (var item in all.Where(x => string.IsNullOrWhiteSpace(term) ||
            x.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
            x.Phone.Contains(term, StringComparison.CurrentCultureIgnoreCase) ||
            x.Note.Contains(term, StringComparison.CurrentCultureIgnoreCase)))
            _visibleApplicants.Add(item);

        _visibleQueue.Clear();
        foreach (var item in all.Where(x => x.Status is "در صف" or "در حال پردازش" or "در انتظار CAPTCHA" or "در انتظار ظرفیت")) _visibleQueue.Add(item);
        if (_visibleQueue.Count > 0 && QueueGrid.SelectedItem is null) QueueGrid.SelectedIndex = 0;

        TotalCount.Text = all.Count.ToString("N0");
        QueueCount.Text = all.Count(x => x.Status is "در صف" or "در حال پردازش" or "در انتظار CAPTCHA" or "در انتظار ظرفیت").ToString("N0");
        DoneCount.Text = all.Count(x => x.Status == "نوبت ثبت شد").ToString("N0");
        ErrorCount.Text = all.Count(x => x.Status is "خطا" or "نیازمند بررسی").ToString("N0");
        ApplicantsGrid.Items.Refresh();
        QueueGrid.Items.Refresh();
    }

    private void Navigate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string page) ShowPage(page);
    }

    private void ShowPage(string page)
    {
        Dashboard.Visibility = page == "Dashboard" ? Visibility.Visible : Visibility.Collapsed;
        Applicants.Visibility = page == "Applicants" ? Visibility.Visible : Visibility.Collapsed;
        Queue.Visibility = page == "Queue" ? Visibility.Visible : Visibility.Collapsed;
        Monitor.Visibility = page == "Monitor" ? Visibility.Visible : Visibility.Collapsed;
        Receipts.Visibility = page == "Receipts" ? Visibility.Visible : Visibility.Collapsed;
        Settings.Visibility = page == "Settings" ? Visibility.Visible : Visibility.Collapsed;
        PageTitle.Text = page switch
        {
            "Dashboard" => "داشبورد",
            "Applicants" => "مدیریت متقاضیان",
            "Queue" => "صف نوبت",
            "Monitor" => "پایش مرورگرها",
            "Receipts" => "بایگانی رسیدها",
            _ => "تنظیمات"
        };
    }

    private void AddApplicant_Click(object sender, RoutedEventArgs e)
    {
        ClearEditor();
        ShowPage("Applicants");
        NameInput.Focus();
    }

    private void Queue_Click(object sender, RoutedEventArgs e) => ShowPage("Queue");
    private void Monitor_Click(object sender, RoutedEventArgs e) => ShowPage("Monitor");

    private void SaveApplicant_Click(object sender, RoutedEventArgs e)
    {
        var name = NameInput.Text.Trim();
        if (name.Length < 2)
        {
            MessageBox.Show("نام و نام خانوادگی را کامل وارد کنید.", "اطلاعات ناقص", MessageBoxButton.OK, MessageBoxImage.Information);
            NameInput.Focus();
            return;
        }

        if (_editingId is Guid id)
        {
            var existing = _store.Applicants.FirstOrDefault(x => x.Id == id);
            if (existing is null) { ClearEditor(); return; }
            existing.Name = string.Join(" ", new[] { name, SurnameInput.Text.Trim() }.Where(v => !string.IsNullOrWhiteSpace(v)));
            existing.Phone = PhoneInput.Text.Trim();
            existing.NationalId = NationalIdInput.Text.Trim();
            existing.City = SelectedCity();
            existing.Note = NoteInput.Text.Trim();
            existing.FormData = ReadNsiaFormData();
            existing.DocumentPath = _selectedDocumentPath;
            if (_selectedDocumentChanged) { existing.CloudDocumentKey = ""; existing.CloudDocumentUploadPending = true; }
            existing.UpdatedAt = DateTimeOffset.UtcNow;
            FormMessage.Text = "پرونده ویرایش شد.";
        }
        else
        {
            _store.Applicants.Add(new Applicant
            {
                Name = string.Join(" ", new[] { name, SurnameInput.Text.Trim() }.Where(v => !string.IsNullOrWhiteSpace(v))),
                Phone = PhoneInput.Text.Trim(),
                NationalId = NationalIdInput.Text.Trim(),
                City = SelectedCity(),
                Note = NoteInput.Text.Trim(),
                FormData = ReadNsiaFormData(),
                DocumentPath = _selectedDocumentPath,
                CloudDocumentUploadPending = !string.IsNullOrWhiteSpace(_selectedDocumentPath) && File.Exists(_selectedDocumentPath),
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            });
            FormMessage.Text = "متقاضی با موفقیت ثبت شد.";
        }

        SaveStore();
        ClearEditor(keepMessage: true);
        Refresh();
        ScheduleCloudSync();
    }

    private string SelectedCity() => (CityInput.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "مشهد";

    private Applicant? SelectedApplicant => ApplicantsGrid.SelectedItem as Applicant;

    private void EditApplicant_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedApplicant is not { } a) { MessageBox.Show("ابتدا یک پرونده را انتخاب کنید."); return; }
        _editingId = a.Id;
        NameInput.Text = a.Name;
        PhoneInput.Text = a.Phone;
        NationalIdInput.Text = a.NationalId;
        NoteInput.Text = a.Note;
        _selectedDocumentPath = a.DocumentPath;
        DocumentPathText.Text = string.IsNullOrWhiteSpace(a.DocumentPath) ? "فایلی انتخاب نشده" : Path.GetFileName(a.DocumentPath);
        CityInput.SelectedIndex = a.City == "زاهدان" ? 1 : 0;
        LoadNsiaFormData(a.FormData ?? new(StringComparer.OrdinalIgnoreCase));
        SaveApplicantButton.Content = "ذخیره تغییرات";
        CancelEditButton.Visibility = Visibility.Visible;
        ShowPage("Applicants");
    }

    private void RefreshReceipts_Click(object sender, RoutedEventArgs e) => RefreshReceiptList();

    private void RefreshReceiptList()
    {
        try
        {
            Directory.CreateDirectory(ReceiptRoot);
            _visibleReceipts.Clear();
            foreach (var folder in Directory.EnumerateDirectories(ReceiptRoot)
                         .Where(path => !Path.GetFileName(path).Contains(".tmp-", StringComparison.OrdinalIgnoreCase)
                                     && !Path.GetFileName(path).Contains(".bak-", StringComparison.OrdinalIgnoreCase))
                         .OrderByDescending(Directory.GetLastWriteTime))
            {
                var name = Path.GetFileName(folder);
                var applicantId = "";
                var displayName = name;
                var jsonPath = Path.Combine(folder, "applicant.json");
                if (File.Exists(jsonPath))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
                        var root = doc.RootElement;
                        if (root.TryGetProperty("Name", out var n)) displayName = n.GetString() ?? displayName;
                        if (root.TryGetProperty("Id", out var id)) applicantId = id.ToString();
                    }
                    catch { /* Keep the folder visible even if its metadata is damaged. */ }
                }
                _visibleReceipts.Add(new ReceiptArchiveEntry
                {
                    Name = displayName, ApplicantId = applicantId, Folder = folder,
                    ModifiedAt = Directory.GetLastWriteTime(folder)
                });
            }
            ReceiptStatus.Text = $"{_visibleReceipts.Count:N0} پرونده رسید در بایگانی محلی";
        }
        catch (Exception ex) { ReceiptStatus.Text = "خواندن بایگانی ناموفق بود: " + ex.Message; }
    }

    private void OpenReceiptFolder_Click(object sender, RoutedEventArgs e)
    {
        if (ReceiptGrid.SelectedItem is not ReceiptArchiveEntry item)
        {
            MessageBox.Show("ابتدا یک رسید را از فهرست انتخاب کنید.");
            return;
        }
        Process.Start(new ProcessStartInfo("explorer.exe", item.Folder) { UseShellExecute = true });
    }

    private void OpenReceiptHtml_Click(object sender, RoutedEventArgs e)
    {
        if (ReceiptGrid.SelectedItem is not ReceiptArchiveEntry item)
        {
            MessageBox.Show("ابتدا یک رسید را از فهرست انتخاب کنید.");
            return;
        }
        var html = Path.Combine(item.Folder, "receipt.html");
        if (!File.Exists(html)) html = Path.Combine(item.Folder, "nsia-response.html");
        if (!File.Exists(html))
        {
            MessageBox.Show("فایل HTML رسید یا پاسخ NSIA در این پوشه وجود ندارد.", "بایگانی رسید", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Process.Start(new ProcessStartInfo(html) { UseShellExecute = true });
    }

    private async void QueueToCloud_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedApplicant is not { } applicant)
        {
            MessageBox.Show("ابتدا متقاضی موردنظر را انتخاب کنید.", "صف ابری", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (string.IsNullOrWhiteSpace(_agentToken))
        {
            MessageBox.Show("برای ارسال به صف ابری، ابتدا توکن Agent را در تنظیمات ذخیره کنید.", "صف ابری", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (applicant.Status is "نوبت ثبت شد" or "در حال پردازش")
        {
            MessageBox.Show("پرونده موفق یا در حال پردازش را نمی‌توان دوباره به صف ابری فرستاد.", "صف ابری", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (applicant.City is not ("مشهد" or "زاهدان"))
        {
            MessageBox.Show("شهر نوبت باید مشهد یا زاهدان باشد.", "صف ابری", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var missing = GetMissingNsiaFields(applicant);
        if (!string.IsNullOrWhiteSpace(applicant.CloudDocumentKey))
            missing.RemoveAll(x => x.Contains("مدرک", StringComparison.OrdinalIgnoreCase));
        if (missing.Count > 0)
        {
            MessageBox.Show("پرونده پیش از ورود به صف ابری باید کامل شود:\n" + string.Join("\n", missing), "صف ابری", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(applicant.CloudDocumentKey)
            && (string.IsNullOrWhiteSpace(applicant.DocumentPath) || !File.Exists(applicant.DocumentPath)))
        {
            MessageBox.Show("برای صف ابری باید فایل مدرک واقعی پرونده موجود باشد.", "صف ابری", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _store.WorkerUrl + "/api/agent/health");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _agentToken);
            using var response = await Http.SendAsync(request);
            if (!response.IsSuccessStatusCode) throw new HttpRequestException($"بررسی فضای ابری ناموفق بود: {(int)response.StatusCode}");
            using var health = await response.Content.ReadFromJsonAsync<JsonDocument>() ?? throw new InvalidDataException("پاسخ سلامت فضای ابری خالی است.");
            if (!health.RootElement.TryGetProperty("documentStorageReady", out var ready) || ready.ValueKind != JsonValueKind.True)
            {
                MessageBox.Show("فضای R2 هنوز فعال نیست. پرونده را در صف محلی نگه دارید یا ابتدا R2 را در Cloudflare فعال کنید.", "صف ابری", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            applicant.CloudQueueEnabled = true;
            applicant.CloudDocumentUploadPending = applicant.CloudDocumentUploadPending || string.IsNullOrWhiteSpace(applicant.CloudDocumentKey);
            applicant.Status = "در صف";
            applicant.NextAttemptAt = null;
            applicant.UpdatedAt = DateTimeOffset.UtcNow;
            SaveStore();
            Refresh();
            _nextCloudClaimAttemptAt = DateTimeOffset.MinValue;
            await SyncCloudAsync(false);
            FormMessage.Text = "پرونده برای اشتراک‌گذاری ابری علامت‌گذاری شد؛ Claim فقط پس از تأیید بارگذاری مدرک انجام می‌شود.";
        }
        catch (Exception ex)
        {
            MessageBox.Show("ارسال پرونده به صف ابری ناموفق بود: " + ex.Message, "صف ابری", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SaveReceipt_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedApplicant is not { } applicant)
        {
            MessageBox.Show("ابتدا متقاضی موردنظر را از فهرست انتخاب کنید.", "ذخیره رسید", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            var folder = ReceiptExporter.Export(applicant, ReceiptRoot);
            RefreshReceiptList();
            FormMessage.Text = "پوشه رسید متقاضی ساخته شد: " + folder;
            var open = MessageBox.Show(
                $"پرونده رسید ساخته شد.\n\n{folder}\n\nپوشه باز شود؟\nمحتویات: receipt.html، receipt.jpg، letterhead.svg، applicant.json و کپی مدرک (در صورت وجود).\n\nاین رسید داخلی PROGE است و تأییدیه رسمی نوبت محسوب نمی‌شود.",
                "ذخیره رسید", MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (open == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo("explorer.exe", folder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show("ساخت پوشه رسید ناموفق بود: " + ex.Message, "ذخیره رسید", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DeleteApplicant_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedApplicant is not { } a) { MessageBox.Show("ابتدا یک پرونده را انتخاب کنید."); return; }
        if (MessageBox.Show($"پرونده «{a.Name}» حذف شود؟", "تأیید حذف", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _store.DeletedApplicantIds.Add(a.Id.ToString());
        _store.Applicants.Remove(a);
        SaveStore();
        ClearEditor();
        Refresh();
        ScheduleCloudSync();
    }

    private void ClearEditor(bool keepMessage = false)
    {
        _editingId = null;
        NameInput.Clear();
        PhoneInput.Clear();
        NationalIdInput.Clear();
        NoteInput.Clear();
        _selectedDocumentPath = "";
        _selectedDocumentChanged = false;
        DocumentPathText.Text = "فایلی انتخاب نشده";
        LoadNsiaFormData(new(StringComparer.OrdinalIgnoreCase));
        CityInput.SelectedIndex = 0;
        SaveApplicantButton.Content = "ثبت متقاضی";
        CancelEditButton.Visibility = Visibility.Collapsed;
        if (!keepMessage) FormMessage.Text = "";
    }

    private void CancelEdit_Click(object sender, RoutedEventArgs e) => ClearEditor();

    private void SearchInput_TextChanged(object sender, TextChangedEventArgs e) => Refresh();

    private void Enqueue_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedApplicant is not { } a) { MessageBox.Show("ابتدا متقاضی را انتخاب کنید."); return; }
        var missing = GetMissingNsiaFields(a);
        if (missing.Count > 0) { MessageBox.Show("برای ورود به صف، اطلاعات فرم NSIA و فایل مدرک را کامل کنید:\n\n" + string.Join("، ", missing), "پرونده ناقص", MessageBoxButton.OK, MessageBoxImage.Warning); _editingId = a.Id; LoadNsiaFormData(a.FormData); _selectedDocumentPath = a.DocumentPath; DocumentPathText.Text = string.IsNullOrWhiteSpace(a.DocumentPath) ? "فایلی انتخاب نشده" : Path.GetFileName(a.DocumentPath); ShowPage("Applicants"); return; }
        if (a.Status == "در صف") { MessageBox.Show("این پرونده از قبل در صف است."); return; }
        a.Status = "در صف";
        a.UpdatedAt = DateTimeOffset.UtcNow;
        SaveStore();
        Refresh();
        QueueGrid.SelectedItem = _visibleQueue.FirstOrDefault(x => x.Id == a.Id) ?? _visibleQueue.FirstOrDefault();
        ScheduleCloudSync();
    }

    private async void Complete_Click(object sender, RoutedEventArgs e)
    {
        if (QueueGrid.SelectedItem is not Applicant a) { MessageBox.Show("پرونده‌ای از صف انتخاب کنید."); return; }
        if (MessageBox.Show($"آیا نتیجه موفق پرونده «{a.Name}» را تأیید می‌کنید؟", "تأیید اپراتور", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (_activeCloudClaimId == a.Id.ToString() && !await SetCloudClaimStatusAsync(a.Id, "موفق")) return;
        a.Status = "نوبت ثبت شد";
        a.UpdatedAt = DateTimeOffset.UtcNow;
        SaveStore();
        Refresh();
        _nextCloudClaimAttemptAt = DateTimeOffset.MinValue;
        if (_store.AutoQueue && _visibleQueue.Count > 0) QueueGrid.SelectedIndex = 0;
        QueueStatus.Text = _visibleQueue.Count == 0 ? "صف محلی خالی است؛ دریافت پرونده ابری بعدی..." : $"پرونده بعدی: {_visibleQueue[0].Name}";
        ScheduleCloudSync();
    }

    private async void RemoveQueue_Click(object sender, RoutedEventArgs e)
    {
        if (QueueGrid.SelectedItem is not Applicant a) return;
        if (_activeCloudClaimId == a.Id.ToString() && !await SetCloudClaimStatusAsync(a.Id, "متوقف")) return;
        a.Status = "متوقف";
        a.UpdatedAt = DateTimeOffset.UtcNow;
        SaveStore();
        Refresh();
        if (_visibleQueue.Count > 0) QueueGrid.SelectedIndex = 0;
        ScheduleCloudSync();
    }

    private async void ClaimNextCloud_Click(object sender, RoutedEventArgs e) => await ClaimNextCloudApplicantAsync(true);

    private async Task ClaimNextCloudApplicantAsync(bool showMessage, string? cityFilter = null)
    {
        if (string.IsNullOrWhiteSpace(_agentToken)) { if (showMessage) MessageBox.Show("ابتدا توکن Agent را در تنظیمات وارد و ذخیره کنید."); return; }
        if (!string.IsNullOrWhiteSpace(_activeCloudClaimId)) { if (showMessage) MessageBox.Show("یک پرونده ابری در حال پردازش است."); return; }
        if (_claimingCloud) return;
        if (!showMessage) _nextCloudClaimAttemptAt = DateTimeOffset.UtcNow.AddSeconds(30);
        _claimingCloud = true;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, _store.WorkerUrl + "/api/agent/claim");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _agentToken);
            request.Content = JsonContent.Create(new { agentId = _store.AgentId, leaseSeconds = 180, city = cityFilter ?? "" });
            using var response = await Http.SendAsync(request);
            if (!response.IsSuccessStatusCode) throw new HttpRequestException($"دریافت پرونده ناموفق بود: {(int)response.StatusCode}");
            using var doc = await response.Content.ReadFromJsonAsync<JsonDocument>() ?? throw new InvalidDataException("پاسخ صف ابری خالی است.");
            var item = doc.RootElement.GetProperty("item");
            if (item.ValueKind == JsonValueKind.Null)
            {
                QueueStatus.Text = "صف ابری خالی است.";
                if (showMessage) MessageBox.Show("در حال حاضر پرونده آماده‌ای در صف ابری وجود ندارد.");
                return;
            }
            var idText = item.GetProperty("id").GetString() ?? "";
            if (!Guid.TryParse(idText, out var claimedId)) throw new InvalidDataException("شناسه پرونده ابری معتبر نیست.");
            _activeCloudClaimId = idText;
            _store.ActiveCloudClaimId = idText;
            SaveStore();
            var documentKey = item.TryGetProperty("documentKey", out var documentKeyElement) ? documentKeyElement.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(documentKey)) throw new InvalidDataException("پرونده Claim شد اما شناسه مدرک خصوصی آن وجود ندارد.");
            var applicant = _store.Applicants.FirstOrDefault(x => x.Id == claimedId);
            if (applicant is null)
            {
                applicant = new Applicant { Id = claimedId };
                _store.Applicants.Add(applicant);
            }
            applicant.Name = item.GetProperty("fullName").GetString() ?? "";
            applicant.City = item.GetProperty("city").GetString() ?? "مشهد";
            applicant.NationalId = item.TryGetProperty("nationalId", out var nationalId) ? nationalId.GetString() ?? "" : "";
            applicant.Phone = item.TryGetProperty("phone", out var phone) ? phone.GetString() ?? "" : "";
            applicant.Note = item.TryGetProperty("notes", out var notes) ? notes.GetString() ?? "" : "";
            applicant.FormData = item.TryGetProperty("formData", out var formDataElement)
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(formDataElement.GetRawText()) ?? new(StringComparer.OrdinalIgnoreCase)
                : new(StringComparer.OrdinalIgnoreCase);
            applicant.CloudQueueEnabled = true;
            var keepPendingLocalDocument = applicant.CloudDocumentUploadPending && !string.IsNullOrWhiteSpace(applicant.DocumentPath) && File.Exists(applicant.DocumentPath);
            if (!keepPendingLocalDocument)
            {
                applicant.DocumentPath = await DownloadCloudDocumentAsync(claimedId);
                if (!File.Exists(applicant.DocumentPath)) throw new FileNotFoundException("فایل مدرک Claim‌شده در پوشه محلی ایجاد نشد.");
                applicant.CloudDocumentKey = documentKey;
                applicant.CloudDocumentUploadPending = false;
            }
            applicant.FormData["document_ready"] = "true";
            applicant.Status = "در صف";
            applicant.NextAttemptAt = null;
            if (item.TryGetProperty("createdAt", out var createdAt) && DateTimeOffset.TryParse(createdAt.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var created))
                applicant.CreatedAt = created;
            applicant.UpdatedAt = DateTimeOffset.UtcNow;
            SaveStore();
            Refresh();
            if (applicant is not null)
            {
                ShowPage("Queue");
                QueueGrid.SelectedItem = applicant;
                QueueGrid.ScrollIntoView(applicant);
                QueueStatus.Text = $"پرونده «{applicant.Name}» به این Agent واگذار شد؛ پس از انجام مجاز کار، نتیجه را تأیید کنید.";
            }
            if (showMessage) MessageBox.Show("پرونده بعدی از صف ابری دریافت شد.");
        }
        catch (Exception ex)
        {
            if (Guid.TryParse(_activeCloudClaimId, out var failedClaim))
            {
                if (!await SetCloudClaimStatusAsync(failedClaim, "در انتظار"))
                {
                    QueueStatus.Text = "خطای دریافت رخ داد و آزادسازی Lease تأیید نشد؛ مالکیت تا تعیین تکلیف حفظ می‌شود.";
                    if (showMessage) MessageBox.Show(ex.Message, "صف ابری", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }
            _activeCloudClaimId = null;
            _store.ActiveCloudClaimId = "";
            SaveStore();
            QueueStatus.Text = "خطا در دریافت پرونده ابری.";
            if (showMessage) MessageBox.Show(ex.Message, "صف ابری", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { _claimingCloud = false; }
    }

    private async Task ReleaseActiveCloudClaimAsync(Guid id, string status)
    {
        if (string.Equals(_activeCloudClaimId, id.ToString(), StringComparison.OrdinalIgnoreCase))
            await SetCloudClaimStatusAsync(id, status);
    }

    private async Task<bool> SetCloudClaimStatusAsync(Guid id, string status)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Patch, _store.WorkerUrl + "/api/agent/applicants/" + id);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _agentToken);
            request.Content = JsonContent.Create(new { agentId = _store.AgentId, status });
            using var response = await Http.SendAsync(request);
            if (!response.IsSuccessStatusCode) throw new HttpRequestException($"ثبت نتیجه در صف ابری ناموفق بود: {(int)response.StatusCode}");
            _activeCloudClaimId = null;
            _store.ActiveCloudClaimId = "";
            SaveStore();
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "صف ابری", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private async Task RenewActiveLeaseAsync()
    {
        if (!Guid.TryParse(_activeCloudClaimId, out var id) || string.IsNullOrWhiteSpace(_agentToken)) return;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, _store.WorkerUrl + "/api/agent/renew");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _agentToken);
            request.Content = JsonContent.Create(new { agentId = _store.AgentId, applicantId = id.ToString(), leaseSeconds = 180 });
            using var response = await Http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                StopLostCloudClaim(id, "سرور تمدید Lease را نپذیرفت؛ برای جلوگیری از پردازش تکراری، ادامه متوقف شد.");
        }
        catch (Exception ex)
        {
            StopLostCloudClaim(id, "ارتباط برای تمدید Lease برقرار نشد؛ ادامه امن متوقف شد: " + ex.Message);
            StatusText.Text = "● تمدید مالکیت صف ابری ناموفق بود";
        }
    }

    private void StopLostCloudClaim(Guid id, string reason)
    {
        _activeCloudClaimId = null;
        _store.ActiveCloudClaimId = "";
        var lost = _store.Applicants.FirstOrDefault(x => x.Id == id);
        if (lost is not null)
        {
            lost.Status = "نیازمند بررسی";
            AppendApplicantNote(lost, reason);
            lost.UpdatedAt = DateTimeOffset.UtcNow;
        }
        if (_activeAutomationApplicantId == id)
        {
            _activeAutomationApplicantId = null;
            _preparedApplicantId = null;
            _submissionTriggered = false;
            _resultHandled = true;
            CleanupDecryptedDocument();
            try { AppointmentBrowser.CoreWebView2?.Navigate("about:blank"); } catch { }
            AutomationStatus.Text = "مالکیت پرونده ابری قابل تأیید نیست؛ ارسال متوقف و پرونده برای بررسی انسانی کنار گذاشته شد.";
        }
        SaveStore();
        Refresh();
        QueueStatus.Text = "Lease ابری قابل تمدید نبود؛ پرونده نیازمند بررسی شد.";
    }

    private const string AppointmentFormUrl = "https://ivsf.gsia.gov.af/appointment_form";

    private async Task EnsureAutomationBrowserAsync()
    {
        if (_browserInitialized) return;
        await AppointmentBrowser.EnsureCoreWebView2Async();
        AppointmentBrowser.CoreWebView2.Settings.AreDevToolsEnabled = true;
        AppointmentBrowser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
        AppointmentBrowser.CoreWebView2.NavigationCompleted += Browser_NavigationCompleted;
        _browserInitialized = true;
        BrowserStatus.Text = "نشست Edge داخلی آماده است.";
    }

    private async void StartMonitoring_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await EnsureAutomationBrowserAsync();
            if (!string.IsNullOrWhiteSpace(_agentToken))
            {
                for (var wait = 0; _syncing && wait < 300; wait++) await Task.Delay(100);
                if (!_syncing) await SyncCloudAsync(false);
            }
            _store.MonitoringEnabled = true;
            SaveStore();
            ShowPage("Monitor");
            AutomationStatus.Text = "پایش فعال شد؛ زاهدان فوری و مشهد طبق ساعت مجاز پردازش می‌شوند.";
        }
        catch (Exception ex)
        {
            _store.MonitoringEnabled = false;
            SaveStore();
            AutomationStatus.Text = "راه‌اندازی مرورگر یا همگام‌سازی اولیه ناموفق بود؛ پایش برای جلوگیری از پردازش ناقص متوقف شد: " + ex.Message;
        }
    }

    private void PauseMonitoring_Click(object sender, RoutedEventArgs e)
    {
        _store.MonitoringEnabled = false;
        SaveStore();
        AutomationStatus.Text = _submissionTriggered
            ? "پایش صف متوقف شد؛ اما پاسخ ارسال جاری برای جلوگیری از ثبت تکراری همچنان بررسی می‌شود."
            : _activeAutomationApplicantId is null
                ? "پایش متوقف شد."
                : "پایش صف متوقف شد؛ نشست فعلی و CAPTCHA باز می‌ماند و پس از شروع مجدد ادامه می‌یابد.";
    }

    private async void OpenAppointmentForm_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await EnsureAutomationBrowserAsync();
            ShowPage("Monitor");
            AppointmentBrowser.CoreWebView2.Navigate(AppointmentFormUrl);
        }
        catch (Exception ex) { AutomationStatus.Text = "بازکردن فرم ناموفق بود: " + ex.Message; }
    }

    private async void AutomationTimer_Tick(object? sender, EventArgs e)
    {
        if ((!_store.MonitoringEnabled && !_submissionTriggered) || _automationBusy) return;
        _automationBusy = true;
        try
        {
            if (_activeAutomationApplicantId is Guid activeId)
            {
                await InspectAutomationPageAsync(activeId);
                return;
            }

            var now = DateTimeOffset.UtcNow;
            var iranTime = TimeZoneInfo.ConvertTime(now, GetIranTimeZone());
            var dueApplicants = _store.Applicants
                .Where(a => a.Status == "در صف" && (a.NextAttemptAt is null || a.NextAttemptAt <= now))
                .OrderBy(a => a.CreatedAt)
                .ToArray();
            var next = dueApplicants.FirstOrDefault(a => a.CloudQueueEnabled
                    && string.Equals(a.Id.ToString(), _activeCloudClaimId, StringComparison.OrdinalIgnoreCase)
                    && IsCityScheduleDue(a.City, iranTime))
                ?? dueApplicants.FirstOrDefault(a => !a.CloudQueueEnabled && IsCityScheduleDue(a.City, iranTime));
            if (next is null)
            {
                var cloudCandidate = dueApplicants.FirstOrDefault(a => a.CloudQueueEnabled && IsCityScheduleDue(a.City, iranTime));
                if (_store.AutoQueue && string.IsNullOrWhiteSpace(_activeCloudClaimId) && cloudCandidate is not null && DateTimeOffset.UtcNow >= _nextCloudClaimAttemptAt)
                {
                    _nextCloudClaimAttemptAt = DateTimeOffset.UtcNow.AddSeconds(30);
                    await ClaimNextCloudApplicantAsync(false, cloudCandidate.City);
                }
                AutomationStatus.Text = "پایش فعال است؛ منتظر ساعت مجاز، Claim معتبر ابری یا پرونده محلی در صف.";
                return;
            }

            var missing = GetMissingNsiaFields(next);
            if (missing.Count > 0)
            {
                await MarkApplicantForReviewAsync(next, "اطلاعات یا مدرک ناقص: " + string.Join("، ", missing));
                AutomationStatus.Text = $"پرونده «{next.Name}» ناقص بود؛ یادداشت شد و پرونده بعدی بررسی می‌شود.";
                return;
            }

            await EnsureAutomationBrowserAsync();
            _activeAutomationApplicantId = next.Id;
            _preparedApplicantId = null;
            _resultHandled = false;
            _submissionTriggered = false;
            next.Status = "در حال پردازش";
            next.Attempts++;
            next.UpdatedAt = DateTimeOffset.UtcNow;
            SaveStore();
            Refresh();
            ShowPage("Monitor");
            AutomationStatus.Text = $"در حال بازکردن فرم برای «{next.Name}» ({next.City})؛ تلاش {next.Attempts}.";
            AppointmentBrowser.CoreWebView2.Navigate(AppointmentFormUrl);
        }
        catch (Exception ex)
        {
            AutomationStatus.Text = "خطای پایش: " + ex.Message;
            if (_activeAutomationApplicantId is Guid failedId
                && _store.Applicants.FirstOrDefault(x => x.Id == failedId) is { } failed)
            {
                CleanupDecryptedDocument();
                if (_submissionTriggered)
                {
                    await ReleaseActiveCloudClaimAsync(failedId, "خطا");
                    await MarkApplicantForReviewAsync(failed, "پس از شروع ارسال، خطای داخلی/مرورگر رخ داد و نتیجه NSIA نامشخص است؛ برای جلوگیری از رزرو تکراری، ارسال خودکار تکرار نشد. جزئیات: " + ex.Message);
                }
                else
                {
                    await ReleaseActiveCloudClaimAsync(failedId, "در انتظار");
                    failed.Status = "در صف";
                    failed.NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(_store.RetryMinutes, 1, 60));
                    failed.UpdatedAt = DateTimeOffset.UtcNow;
                    AppendApplicantNote(failed, $"خطای موقت پایش/مرورگر؛ تلاش مجدد در {failed.NextAttemptAt:yyyy/MM/dd HH:mm}. جزئیات: {ex.Message}");
                    SaveStore();
                    Refresh();
                    ScheduleCloudSync();
                }
                _activeAutomationApplicantId = null;
                _preparedApplicantId = null;
                _submissionTriggered = false;
                _resultHandled = true;
            }
        }
        finally { _automationBusy = false; }
    }

    private static TimeZoneInfo GetIranTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran"); }
    }

    private bool IsCityScheduleDue(string city, DateTimeOffset iranNow)
    {
        if (city == "زاهدان" && _store.ZahedanImmediate) return true;
        var raw = city == "زاهدان" ? _store.ScheduleZahedan : _store.Schedule;
        return TimeSpan.TryParse(raw, CultureInfo.InvariantCulture, out var due) && iranNow.TimeOfDay >= due;
    }

    private async void Browser_NavigationCompleted(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_activeAutomationApplicantId is not Guid id || (!_store.MonitoringEnabled && !_submissionTriggered) || _resultHandled) return;
        if (!e.IsSuccess)
        {
            var wasSubmitted = _submissionTriggered;
            CleanupDecryptedDocument();
            var interrupted = _store.Applicants.FirstOrDefault(x => x.Id == id);
            if (wasSubmitted)
            {
                // A failed navigation after clicking submit is ambiguous: NSIA may have accepted the POST.
                // Never retry automatically, otherwise the same applicant could receive duplicate appointments.
                await ReleaseActiveCloudClaimAsync(id, "خطا");
                if (interrupted is not null)
                    await MarkApplicantForReviewAsync(interrupted, $"اتصال پس از ارسال فرم قطع شد و نتیجه NSIA نامشخص است؛ پیش از هر تلاش مجدد، سامانه را دستی بررسی کنید. خطای مرورگر: {e.WebErrorStatus}");
                AutomationStatus.Text = "ارتباط پس از ارسال قطع شد؛ برای جلوگیری از نوبت تکراری، پرونده به بررسی انسانی منتقل شد و خودکار تکرار نمی‌شود.";
            }
            else
            {
                await ReleaseActiveCloudClaimAsync(id, "در انتظار");
                if (interrupted is not null)
                {
                    interrupted.Status = "در صف";
                    interrupted.NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(_store.RetryMinutes, 1, 60));
                    interrupted.UpdatedAt = DateTimeOffset.UtcNow;
                    AppendApplicantNote(interrupted, $"بارگذاری اولیه صفحه/اتصال اینترنت ناموفق بود؛ تلاش مجدد در {interrupted.NextAttemptAt:yyyy/MM/dd HH:mm} برنامه‌ریزی شد. خطا: {e.WebErrorStatus}");
                    SaveStore(); Refresh(); ScheduleCloudSync();
                }
                AutomationStatus.Text = "بارگذاری اولیه فرم ناموفق بود؛ همان پرونده با فاصله مجاز دوباره تلاش خواهد شد.";
            }
            _activeAutomationApplicantId = null;
            _preparedApplicantId = null;
            _submissionTriggered = false;
            _resultHandled = true;
            return;
        }
        try
        {
            var uri = AppointmentBrowser.Source?.AbsoluteUri ?? "";
            if (uri.Contains("/appointment_form", StringComparison.OrdinalIgnoreCase) && _preparedApplicantId != id)
                await PrepareApplicantFormAsync(id);
            else
                await InspectAutomationPageAsync(id);
        }
        catch (Exception ex)
        {
            CleanupDecryptedDocument();
            if (_activeAutomationApplicantId is Guid failedId && _store.Applicants.FirstOrDefault(x => x.Id == failedId) is { } failed)
            {
                await ReleaseActiveCloudClaimAsync(failedId, "خطا");
                await MarkApplicantForReviewAsync(failed, "آماده‌سازی مرورگر/بارگذاری مدرک ناموفق بود: " + ex.Message);
                _activeAutomationApplicantId = null;
                _preparedApplicantId = null;
                _submissionTriggered = false;
                _resultHandled = true;
            }
            AutomationStatus.Text = "آماده‌سازی فرم ناموفق بود: " + ex.Message;
        }
    }

    private async Task PrepareApplicantFormAsync(Guid id)
    {
        var applicant = _store.Applicants.FirstOrDefault(x => x.Id == id);
        if (applicant is null) { _activeAutomationApplicantId = null; return; }
        await AttachApplicantDocumentAsync(applicant.DocumentPath);
        var data = new Dictionary<string, string>(applicant.FormData ?? new(), StringComparer.OrdinalIgnoreCase);
        data["name"] = data.GetValueOrDefault("name", applicant.Name);
        data["phone_number"] = data.GetValueOrDefault("phone_number", applicant.Phone);
        data["team"] = applicant.City == "زاهدان" ? "team2" : "team3";
        var json = JsonSerializer.Serialize(data);
        var script = $@"(() => {{
            const d = {json};
            const set = (name, value) => {{
                const el = document.querySelector('[name=""' + name + '""]');
                if (!el || el.type === 'file' || name === '_token') return false;
                el.value = value ?? '';
                el.dispatchEvent(new Event('input', {{ bubbles: true }}));
                el.dispatchEvent(new Event('change', {{ bubbles: true }}));
                return true;
            }};
            for (const [k,v] of Object.entries(d)) set(k,v);
            set('team', d.team);
            if (typeof showSubOptions === 'function') showSubOptions();
            const detail = d.team === 'team2' ? 'team2_detail' : 'team3_detail';
            set(detail, 'foreign');
            const form = document.querySelector('.appointment-form');
            if (!form) return JSON.stringify({{ok:false,error:'فرم اصلی NSIA پیدا نشد'}});
            if (!form.reportValidity())
                return JSON.stringify({{ok:false,error:'اعتبارسنجی فیلدهای فرم ناموفق است'}});
            return JSON.stringify({{ok:true,stage:'ready'}});
        }})();";
        var raw = await AppointmentBrowser.CoreWebView2.ExecuteScriptAsync(script);
        var response = JsonDocument.Parse(JsonSerializer.Deserialize<string>(raw) ?? "{}").RootElement;
        if (!response.TryGetProperty("ok", out var ok) || !ok.GetBoolean())
        {
            var reason = response.TryGetProperty("error", out var error) ? error.GetString() ?? "فرم تکمیل نشد" : "فرم تکمیل نشد";
            _preparedApplicantId = null;
            CleanupDecryptedDocument();
            await MarkApplicantForReviewAsync(applicant, reason);
            _activeAutomationApplicantId = null;
            AutomationStatus.Text = $"پرونده «{applicant.Name}» برای بررسی انسانی کنار گذاشته شد: {reason}";
            return;
        }

        _preparedApplicantId = id;
        _submissionTriggered = false;
        applicant.Status = "در انتظار CAPTCHA";
        applicant.UpdatedAt = DateTimeOffset.UtcNow;
        SaveStore();
        Refresh();
        AutomationStatus.Text = $"اطلاعات «{applicant.Name}» تکمیل شد؛ برنامه CAPTCHA را دور نمی‌زند. پس از تشخیص تأیید انسانی، ارسال فرم انجام می‌شود.";
    }

    private async Task TrySubmitAfterHumanCaptchaAsync(Guid id, Applicant applicant)
    {
        if (_submissionTriggered || _preparedApplicantId != id || AppointmentBrowser.CoreWebView2 is null) return;
        const string script = @"(() => {
            const form = document.querySelector('.appointment-form');
            if (!form) return JSON.stringify({state:'invalid',error:'فرم اصلی NSIA پیدا نشد'});
            const captchaCandidates = [...document.querySelectorAll('.g-recaptcha,.h-captcha,.cf-turnstile,[data-sitekey],iframe[src*=""recaptcha""],iframe[src*=""hcaptcha""],iframe[src*=""challenges.cloudflare.com""],img[src*=""captcha"" i],input[name*=""captcha"" i],input[id*=""captcha"" i],input[placeholder*=""captcha"" i]')];
            const captchaWidget = captchaCandidates.some(el => { const r=el.getBoundingClientRect(),s=getComputedStyle(el); return r.width>0&&r.height>0&&s.display!=='none'&&s.visibility!=='hidden'; });
            const tokens = ['g-recaptcha-response','h-captcha-response','cf-turnstile-response']
                .map(n => document.querySelector('[name=""' + n + '""]')?.value || '')
                .some(v => v.trim().length > 0)
                || [...document.querySelectorAll('input[name*=""captcha"" i],input[id*=""captcha"" i],input[placeholder*=""captcha"" i]')].some(el => el.value.trim().length > 0);
            if (captchaWidget && !tokens) return JSON.stringify({state:'waiting-captcha'});
            if (!form.reportValidity()) return JSON.stringify({state:'invalid',error:'اعتبارسنجی فرم ناموفق است؛ اطلاعات را بررسی کنید.'});
            const btn = document.getElementById('submitAppointment')
                || form.querySelector('button[type=""submit""],input[type=""submit""]');
            if (!btn) return JSON.stringify({state:'invalid',error:'دکمه ارسال فرم پیدا نشد'});
            btn.click();
            return JSON.stringify({state:'submitted'});
        })();";
        _submissionTriggered = true;
        var raw = await AppointmentBrowser.CoreWebView2.ExecuteScriptAsync(script);
        var resultText = JsonSerializer.Deserialize<string>(raw) ?? "{}";
        using var result = JsonDocument.Parse(resultText);
        var state = result.RootElement.TryGetProperty("state", out var stateNode) ? stateNode.GetString() : "";
        if (state == "waiting-captcha")
        {
            _submissionTriggered = false;
            AutomationStatus.Text = $"فرم «{applicant.Name}» آماده است؛ CAPTCHA را در صفحه مرورگر تکمیل کنید. پس از تأیید، برنامه ارسال را ادامه می‌دهد.";
            return;
        }
        if (state == "invalid")
        {
            _submissionTriggered = false;
            var reason = result.RootElement.TryGetProperty("error", out var errorNode) ? errorNode.GetString() ?? "فرم معتبر نیست." : "فرم معتبر نیست.";
            await MarkApplicantForReviewAsync(applicant, reason);
            _activeAutomationApplicantId = null;
            _preparedApplicantId = null;
            AutomationStatus.Text = $"پرونده «{applicant.Name}» نیازمند اصلاح است: {reason}";
            return;
        }
        if (state != "submitted")
        {
            _submissionTriggered = false;
            throw new InvalidDataException("وضعیت ارسال فرم NSIA قابل تشخیص نیست.");
        }
        AutomationStatus.Text = $"CAPTCHA تأیید شد؛ فرم «{applicant.Name}» ارسال شد و پاسخ سامانه در حال بررسی است.";
    }

    private async Task AttachApplicantDocumentAsync(string filePath)
    {
        if (!File.Exists(filePath)) throw new FileNotFoundException("مدرک متقاضی پیدا نشد.", filePath);
        var uploadPath = filePath;
        if (filePath.EndsWith(".dpapi", StringComparison.OrdinalIgnoreCase))
        {
            var encrypted = await File.ReadAllBytesAsync(filePath);
            var plain = ProtectedData.Unprotect(encrypted, DocumentEntropy, DataProtectionScope.CurrentUser);
            var originalName = Path.GetFileNameWithoutExtension(filePath);
            var extension = Path.GetExtension(originalName);
            var tempFolder = Path.Combine(Path.GetTempPath(), "PROGE", Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            Directory.CreateDirectory(tempFolder);
            uploadPath = Path.Combine(tempFolder, Guid.NewGuid().ToString("N") + extension);
            await File.WriteAllBytesAsync(uploadPath, plain);
            _activeDecryptedDocumentPath = uploadPath;
        }
        var document = await AppointmentBrowser.CoreWebView2.CallDevToolsProtocolMethodAsync("DOM.getDocument", "{}");
        using var rootDoc = JsonDocument.Parse(document);
        var rootNode = rootDoc.RootElement.GetProperty("root").GetProperty("nodeId").GetInt32();
        var query = await AppointmentBrowser.CoreWebView2.CallDevToolsProtocolMethodAsync(
            "DOM.querySelector", JsonSerializer.Serialize(new { nodeId = rootNode, selector = "input[name='document_tazkira']" }));
        using var queryDoc = JsonDocument.Parse(query);
        var nodeId = queryDoc.RootElement.GetProperty("nodeId").GetInt32();
        if (nodeId <= 0) throw new InvalidDataException("فیلد بارگذاری مدرک در فرم پیدا نشد.");
        await AppointmentBrowser.CoreWebView2.CallDevToolsProtocolMethodAsync(
            "DOM.setFileInputFiles", JsonSerializer.Serialize(new { nodeId, files = new[] { uploadPath } }));
    }

    private static void CleanupStaleDecryptedDocuments()
    {
        var root = Path.Combine(Path.GetTempPath(), "PROGE");
        if (!Directory.Exists(root)) return;
        foreach (var folder in Directory.GetDirectories(root))
        {
            var name = Path.GetFileName(folder);
            if (int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var processId))
            {
                try { using var owner = Process.GetProcessById(processId); continue; }
                catch { }
            }
            try { Directory.Delete(folder, recursive: true); } catch { }
        }
    }

    private void CleanupDecryptedDocument()
    {
        var path = _activeDecryptedDocumentPath;
        _activeDecryptedDocumentPath = null;
        if (string.IsNullOrWhiteSpace(path)) return;
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private async Task InspectAutomationPageAsync(Guid id)
    {
        if (_resultHandled || !_browserInitialized || AppointmentBrowser.CoreWebView2 is null) return;
        var script = "JSON.stringify({url:location.href,title:document.title,text:(document.body?.innerText||'').slice(0,8000)})";
        var raw = await AppointmentBrowser.CoreWebView2.ExecuteScriptAsync(script);
        var json = JsonSerializer.Deserialize<string>(raw);
        if (string.IsNullOrWhiteSpace(json)) return;
        using var doc = JsonDocument.Parse(json);
        var url = doc.RootElement.GetProperty("url").GetString() ?? "";
        var text = doc.RootElement.GetProperty("text").GetString() ?? "";
        var applicant = _store.Applicants.FirstOrDefault(x => x.Id == id);
        if (applicant is null) { _activeAutomationApplicantId = null; return; }

        if (ContainsCapacityMessage(text))
        {
            _resultHandled = true;
            CleanupDecryptedDocument();
            applicant.Status = "در صف";
            applicant.NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(_store.RetryMinutes, 1, 60));
            AppendApplicantNote(applicant, $"سامانه در {DateTime.Now:yyyy/MM/dd HH:mm} اعلام کرد ظرفیت تکمیل است؛ تلاش مجدد در {applicant.NextAttemptAt:yyyy/MM/dd HH:mm}.");
            applicant.UpdatedAt = DateTimeOffset.UtcNow;
            SaveStore();
            Refresh();
            _activeAutomationApplicantId = null;
            _preparedApplicantId = null;
            _submissionTriggered = false;
            AutomationStatus.Text = $"ظرفیت برای «{applicant.Name}» تکمیل بود؛ پرونده در صف ماند و در زمان مجاز بعدی دوباره بررسی می‌شود.";
            return;
        }

        if (url.Contains("/appointment_success", StringComparison.OrdinalIgnoreCase))
        {
            await CompleteAppointmentSuccessAsync(applicant, text);
            return;
        }

        if (url.Contains("/appointment_form", StringComparison.OrdinalIgnoreCase) && _preparedApplicantId != id)
        {
            await PrepareApplicantFormAsync(id);
            return;
        }

        if (url.Contains("/appointment_form", StringComparison.OrdinalIgnoreCase)
            && _preparedApplicantId == id && !_submissionTriggered)
        {
            await TrySubmitAfterHumanCaptchaAsync(id, applicant);
            return;
        }

        if (_preparedApplicantId == id && _submissionTriggered
            && (text.Contains("خطا", StringComparison.OrdinalIgnoreCase) || text.Contains("نامعتبر", StringComparison.OrdinalIgnoreCase)
                || text.Contains("required", StringComparison.OrdinalIgnoreCase) || text.Contains("invalid", StringComparison.OrdinalIgnoreCase)))
        {
            _resultHandled = true;
            await MarkApplicantForReviewAsync(applicant, "پاسخ سامانه نیازمند بررسی: " + text[..Math.Min(text.Length, 500)]);
            _activeAutomationApplicantId = null;
            _preparedApplicantId = null;
            AutomationStatus.Text = $"سامانه برای «{applicant.Name}» خطای اطلاعاتی برگرداند؛ یادداشت شد و پرونده بعدی در صف بررسی می‌شود.";
        }
    }

    private static bool ContainsCapacityMessage(string text)
    {
        var value = text.ToLowerInvariant();
        return value.Contains("ظرفیت تکمیل") || value.Contains("ظرفیت پر") || value.Contains("no slots")
            || value.Contains("capacity full") || value.Contains("fully booked") || value.Contains("appointments are full");
    }

    private static string ExtractNsiaConfirmationNumber(string text)
    {
        var patterns = new[]
        {
            @"(?:شماره|کد)\s*(?:پیگیری|تأیید|تایید|نوبت)\s*[:：#-]?\s*([A-Za-z0-9۰-۹٠-٩][A-Za-z0-9۰-۹٠-٩/_-]{3,39})",
            @"(?:tracking|confirmation|appointment|reference)\s*(?:number|no\.?|id|code)\s*[:：#-]?\s*([A-Za-z0-9][A-Za-z0-9/_-]{3,39})"
        };
        foreach (var pattern in patterns)
        {
            var match = Regex.Match(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (match.Success) return match.Groups[1].Value;
        }
        return "";
    }

    private async Task CompleteAppointmentSuccessAsync(Applicant applicant, string pageText)
    {
        if (_resultHandled) return;
        _resultHandled = true;
        CleanupDecryptedDocument();
        var confirmationNumber = ExtractNsiaConfirmationNumber(pageText);
        var confirmed = !string.IsNullOrWhiteSpace(confirmationNumber);
        applicant.Status = confirmed ? "نوبت ثبت شد" : "نیازمند بررسی";
        applicant.NextAttemptAt = null;
        applicant.UpdatedAt = DateTimeOffset.UtcNow;
        var confirmation = pageText.Length > 1500 ? pageText[..1500] : pageText;
        applicant.FormData["nsia_confirmation_text"] = confirmation;
        applicant.FormData["nsia_confirmation_number"] = confirmationNumber;
        AppendApplicantNote(applicant, confirmed
            ? $"شماره تأیید واقعی از صفحه پاسخ NSIA استخراج شد: {confirmationNumber}."
            : "صفحه به مسیر موفقیت NSIA رفت، اما شماره تأیید/پیگیری قابل استخراج نبود؛ برای جلوگیری از اعلام موفقیت غیرقطعی، پرونده نیازمند بررسی پاسخ اصلی سامانه است.");
        SaveStore();
        Refresh();
        await ReleaseActiveCloudClaimAsync(applicant.Id, confirmed ? "موفق" : "خطا");
        var folder = GetReceiptFolderPath(applicant);
        try
        {
            folder = ReceiptExporter.Export(applicant, ReceiptRoot);
        }
        catch (Exception exportError)
        {
            try
            {
                Directory.CreateDirectory(folder);
                await File.WriteAllTextAsync(Path.Combine(folder, "receipt-export-error.txt"),
                    exportError.Message, new UTF8Encoding(false));
            }
            catch { }
        }
        try
        {
            Directory.CreateDirectory(folder);
            var rawHtml = await AppointmentBrowser.CoreWebView2.ExecuteScriptAsync("document.documentElement.outerHTML");
            var responseHtml = JsonSerializer.Deserialize<string>(rawHtml) ?? rawHtml;
            await File.WriteAllTextAsync(Path.Combine(folder, "nsia-response.html"), responseHtml, new UTF8Encoding(false));
            await using var stream = File.Create(Path.Combine(folder, "nsia-response.jpg"));
            await AppointmentBrowser.CoreWebView2.CapturePreviewAsync(
                Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Jpeg, stream);
            RefreshReceiptList();
            AutomationStatus.Text = confirmed
                ? $"نوبت «{applicant.Name}» با شماره تأیید {confirmationNumber} ثبت شد؛ پاسخ اصلی و JPG در {folder} ذخیره شدند."
                : $"صفحه موفقیت باز شد، اما شماره تأیید پیدا نشد؛ پرونده «{applicant.Name}» برای بررسی کنار گذاشته شد. پاسخ در {folder} ذخیره شد.";
        }
        catch (Exception ex)
        {
            RefreshReceiptList();
            AutomationStatus.Text = confirmed
                ? $"شماره تأیید {confirmationNumber} دریافت شد، اما ذخیره پاسخ HTML/JPG با خطا روبه‌رو شد: {ex.Message}"
                : $"شماره تأیید قابل استخراج نبود و ذخیره پاسخ نیز با خطا روبه‌رو شد: {ex.Message}";
        }
        _activeAutomationApplicantId = null;
        _preparedApplicantId = null;
        _submissionTriggered = false;
        QueueStatus.Text = confirmed
            ? $"پرونده «{applicant.Name}» با شماره تأیید {confirmationNumber} تکمیل شد؛ پرونده بعدی بررسی می‌شود."
            : $"پرونده «{applicant.Name}» نیازمند بررسی پاسخ NSIA است؛ پرونده بعدی بررسی می‌شود.";
        ScheduleCloudSync();
    }

    private string GetReceiptFolderPath(Applicant applicant)
    {
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var safe = new string((applicant.Name ?? "").Select(ch =>
            invalid.Contains(ch) || char.IsControl(ch) ? '_' : ch).ToArray()).Trim().TrimEnd('.');
        if (string.IsNullOrWhiteSpace(safe)) safe = "متقاضی";
        if (safe.Length > 60) safe = safe[..60].Trim();
        return Path.Combine(ReceiptRoot, safe + "_" + applicant.Id.ToString("N"));
    }

    private async Task MarkApplicantForReviewAsync(Applicant applicant, string reason)
    {
        if (Guid.TryParse(_activeCloudClaimId, out var claimed) && claimed == applicant.Id)
            await ReleaseActiveCloudClaimAsync(applicant.Id, "خطا");
        applicant.Status = "نیازمند بررسی";
        applicant.NextAttemptAt = null;
        applicant.UpdatedAt = DateTimeOffset.UtcNow;
        AppendApplicantNote(applicant, $"نیازمند بررسی انسانی ({DateTime.Now:yyyy/MM/dd HH:mm}): {reason}");
        SaveStore();
        Refresh();
        ScheduleCloudSync();
    }

    private static void AppendApplicantNote(Applicant applicant, string note)
    {
        applicant.Note = string.IsNullOrWhiteSpace(applicant.Note) ? note : applicant.Note + Environment.NewLine + note;
    }

    private async void SkipCurrentApplicant_Click(object sender, RoutedEventArgs e)
    {
        if (_activeAutomationApplicantId is not Guid id) { AutomationStatus.Text = "پرونده فعالی برای رد کردن وجود ندارد."; return; }
        var applicant = _store.Applicants.FirstOrDefault(x => x.Id == id);
        if (applicant is null) { _activeAutomationApplicantId = null; return; }
        if (MessageBox.Show($"پرونده «{applicant.Name}» با یادداشت مشکل ثبت و از چرخه فعلی خارج شود؟", "ثبت مشکل پرونده", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _resultHandled = true;
        CleanupDecryptedDocument();
        await ReleaseActiveCloudClaimAsync(applicant.Id, "خطا");
        await MarkApplicantForReviewAsync(applicant, "اپراتور مشکل اساسی/مدرک را گزارش کرد؛ پرونده از چرخه خودکار خارج شد.");
        _activeAutomationApplicantId = null;
        _preparedApplicantId = null;
        _submissionTriggered = false;
        AutomationStatus.Text = $"پرونده «{applicant.Name}» یادداشت شد و از چرخه فعلی خارج شد.";
        try { AppointmentBrowser.CoreWebView2.Navigate("about:blank"); } catch { }
    }

    private void Browser_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string browser) return;
        var config = browser switch
        {
            "msedge" => ("msedge", "--new-window"),
            "chrome" => ("chrome", "--new-window"),
            "firefox" => ("firefox", "-new-window"),
            "opera" => ("opera", "--new-window"),
            _ => (browser, "--new-window")
        };
        try
        {
            var startInfo = new ProcessStartInfo(config.Item1) { UseShellExecute = true };
            startInfo.ArgumentList.Add(config.Item2);
            startInfo.ArgumentList.Add(AppointmentFormUrl);
            Process.Start(startInfo);
            _ = ArrangeBrowserAsync(config.Item1);
            BrowserStatus.Text = $"درخواست اجرای پنجره مستقل {browser} ارسال شد.";
        }
        catch (Exception ex) { BrowserStatus.Text = $"اجرای {browser} ناموفق بود: {ex.Message}"; }
    }

    private async void ArrangeAllBrowsers_Click(object sender, RoutedEventArgs e)
    {
        foreach (var name in new[] { "msedge", "firefox", "chrome", "opera" })
        {
            if (Process.GetProcessesByName(name).Any(p => p.MainWindowHandle != IntPtr.Zero))
                await ArrangeBrowserAsync(name);
        }
        BrowserStatus.Text = "چیدمان ذخیره‌شده برای مرورگرهای باز اعمال شد.";
    }

    private async Task ArrangeBrowserAsync(string processName)
    {
        for (var attempt = 0; attempt < 12; attempt++)
        {
            await Task.Delay(500);
            try
            {
                var candidates = Process.GetProcessesByName(processName)
                    .Where(p => p.MainWindowHandle != IntPtr.Zero)
                    .OrderByDescending(p => p.StartTime)
                    .ToList();
                if (candidates.Count == 0) continue;
                var handle = candidates[0].MainWindowHandle;
                var width = Math.Max(320, GetSystemMetrics(0));
                var height = Math.Max(240, GetSystemMetrics(1));
                var layout = processName.ToLowerInvariant() switch
                {
                    "msedge" => _store.EdgeWindow,
                    "firefox" => _store.FirefoxWindow,
                    "chrome" => _store.ChromeWindow,
                    _ => _store.OperaWindow
                };
                var x = Math.Clamp(layout.X, 0, Math.Max(0, width - 320));
                var y = Math.Clamp(layout.Y, 0, Math.Max(0, height - 240));
                var w = Math.Clamp(layout.Width, 320, Math.Max(320, width - x));
                var h = Math.Clamp(layout.Height, 240, Math.Max(240, height - y));
                SetWindowPos(handle, IntPtr.Zero, x, y, w, h, 0x0040);
                BrowserStatus.Text = $"پنجره {processName} در چیدمان مستقل صفحه قرار گرفت.";
                return;
            }
            catch { }
        }
        BrowserStatus.Text = $"مرورگر {processName} اجرا شد؛ مکان‌یابی پنجره توسط ویندوز تأیید نشد.";
    }

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    private async void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        var clockPattern = new Regex(@"^(?:[01]\d|2[0-3]):[0-5]\d$", RegexOptions.CultureInvariant);
        var zahedanImmediate = ZahedanImmediateCheck.IsChecked == true;
        if (!clockPattern.IsMatch(ScheduleInput.Text.Trim()) || !clockPattern.IsMatch(ScheduleZahedanInput.Text.Trim()))
        {
            MessageBox.Show("ساعت شروع مشهد و ساعت جایگزین زاهدان را با قالب 24 ساعته HH:mm وارد کنید؛ نمونه: 08:00."); return;
        }
        if (!int.TryParse(RetryInput.Text, out var minutes) || minutes is < 1 or > 60)
        {
            MessageBox.Show("فاصله بررسی باید بین ۱ تا ۶۰ دقیقه باشد."); return;
        }
        if (!Uri.TryCreate(WorkerUrlInput.Text.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            MessageBox.Show("آدرس Worker باید یک نشانی HTTPS معتبر باشد."); return;
        }

        _store.Schedule = ScheduleInput.Text.Trim();
        _store.ScheduleZahedan = ScheduleZahedanInput.Text.Trim();
        _store.ZahedanImmediate = zahedanImmediate;
        _store.RetryMinutes = minutes;
        _store.AutoQueue = AutoQueueCheck.IsChecked == true;
        _store.StartWithWindows = StartWithWindowsCheck.IsChecked == true;
        try { ApplyWindowsStartup(_store.StartWithWindows); }
        catch (Exception ex) { MessageBox.Show("تنظیم اجرای خودکار ویندوز انجام نشد: " + ex.Message); return; }
        bool ReadLayout(TextBox xBox, TextBox yBox, TextBox wBox, TextBox hBox, out BrowserWindowLayout layout)
        {
            layout = new BrowserWindowLayout();
            if (!int.TryParse(xBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x)
                || !int.TryParse(yBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var y)
                || !int.TryParse(wBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var w)
                || !int.TryParse(hBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var h)
                || x is < 0 or > 10000 || y is < 0 or > 10000 || w is < 320 or > 10000 || h is < 240 or > 10000)
                return false;
            layout = new BrowserWindowLayout { X = x, Y = y, Width = w, Height = h };
            return true;
        }
        if (!ReadLayout(EdgeXInput, EdgeYInput, EdgeWInput, EdgeHInput, out var edge)
            || !ReadLayout(FirefoxXInput, FirefoxYInput, FirefoxWInput, FirefoxHInput, out var firefox)
            || !ReadLayout(ChromeXInput, ChromeYInput, ChromeWInput, ChromeHInput, out var chrome)
            || !ReadLayout(OperaXInput, OperaYInput, OperaWInput, OperaHInput, out var opera))
        {
            MessageBox.Show("مختصات X/Y باید بین صفر تا ۱۰۰۰۰ و ابعاد حداقل ۳۲۰×۲۴۰ و حداکثر ۱۰۰۰۰ باشند.");
            return;
        }
        _store.EdgeWindow = edge;
        _store.FirefoxWindow = firefox;
        _store.ChromeWindow = chrome;
        _store.OperaWindow = opera;
        _store.WorkerUrl = uri.ToString().TrimEnd('/');
        _agentToken = AgentTokenInput.Password.Trim();
        _store.AgentToken = _agentToken;
        _store.SettingsUpdatedAt = DateTimeOffset.UtcNow;
        _store.SettingsSyncPending = !string.IsNullOrWhiteSpace(_agentToken);
        SaveStore();
        await SendHeartbeatAsync();
        await SyncCloudAsync(true);
        MessageBox.Show("تنظیمات ذخیره شد.", "PROGE", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static void ApplyWindowsStartup(bool enabled)
    {
        const string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string valueName = "PROGE";
        using var key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true);
        if (key is null) throw new InvalidOperationException("تنظیم اجرای خودکار ویندوز در رجیستری قابل دسترسی نیست.");
        if (!enabled) { key.DeleteValue(valueName, throwOnMissingValue: false); return; }
        var executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
            throw new InvalidOperationException("مسیر فایل اجرایی PROGE برای اجرای خودکار پیدا نشد.");
        key.SetValue(valueName, "\"" + executable + "\"");
    }

    private async Task<bool> PushCloudSettingsAsync()
    {
        if (string.IsNullOrWhiteSpace(_agentToken)) return false;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, _store.WorkerUrl + "/api/agent/settings");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _agentToken);
            request.Content = JsonContent.Create(new
            {
                mashhadTime = _store.Schedule,
                zahedanTime = _store.ScheduleZahedan,
                zahedanImmediate = _store.ZahedanImmediate ? "true" : "false",
                retryMinutes = _store.RetryMinutes.ToString(CultureInfo.InvariantCulture)
            });
            using var response = await Http.SendAsync(request);
            if (!response.IsSuccessStatusCode) return false;
            using var result = await response.Content.ReadFromJsonAsync<JsonDocument>();
            if (result is null || !result.RootElement.TryGetProperty("updatedAt", out var stamp)
                || !DateTimeOffset.TryParse(stamp.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var updated))
                return false; // Older Worker versions silently ignore zahedanTime; keep retrying until the updated API is deployed.
            _store.SettingsUpdatedAt = updated;
            _store.SettingsSyncPending = false;
            SaveStore();
            return true;
        }
        catch { return false; }
    }

    private async Task<bool> PullCloudSettingsAsync(JsonSerializerOptions options)
    {
        if (string.IsNullOrWhiteSpace(_agentToken)) return false;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _store.WorkerUrl + "/api/agent/settings");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _agentToken);
            using var response = await Http.SendAsync(request);
            if (!response.IsSuccessStatusCode) return false;
            using var result = await response.Content.ReadFromJsonAsync<JsonDocument>(options);
            if (result is null || !result.RootElement.TryGetProperty("settings", out var settings)
                || !settings.TryGetProperty("configured", out var configured) || !configured.GetBoolean()) return true;
            if (!settings.TryGetProperty("updatedAt", out var stamp)
                || !DateTimeOffset.TryParse(stamp.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var remoteUpdated)
                || remoteUpdated <= _store.SettingsUpdatedAt) return true;
            var mashhad = settings.GetProperty("mashhadTime").GetString() ?? "";
            var zahedan = settings.GetProperty("zahedanTime").GetString() ?? "";
            var immediateText = settings.TryGetProperty("zahedanImmediate", out var immediateSetting) ? immediateSetting.GetString() ?? "true" : "true";
            if (!bool.TryParse(immediateText, out var zahedanImmediate)) return false;
            var retryText = settings.GetProperty("retryMinutes").GetString() ?? "";
            var clockPattern = new Regex(@"^(?:[01]\d|2[0-3]):[0-5]\d$", RegexOptions.CultureInvariant);
            if (!clockPattern.IsMatch(mashhad) || !clockPattern.IsMatch(zahedan)
                || !int.TryParse(retryText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var retry)
                || retry is < 1 or > 60) return false;
            _store.Schedule = mashhad;
            _store.ScheduleZahedan = zahedan;
            _store.ZahedanImmediate = zahedanImmediate;
            _store.RetryMinutes = retry;
            _store.SettingsUpdatedAt = remoteUpdated;
            ScheduleInput.Text = mashhad;
            ScheduleZahedanInput.Text = zahedan;
            ZahedanImmediateCheck.IsChecked = zahedanImmediate;
            RetryInput.Text = retry.ToString(CultureInfo.InvariantCulture);
            SaveStore();
            return true;
        }
        catch { return false; }
    }

    private void ScheduleCloudSync() { if (!string.IsNullOrWhiteSpace(_agentToken)) _ = SyncCloudAsync(false); }

    private async void SyncNow_Click(object sender, RoutedEventArgs e) => await SyncCloudAsync(true);

    private async Task SyncCloudAsync(bool showResult)
    {
        if (_syncing || string.IsNullOrWhiteSpace(_agentToken) || string.IsNullOrWhiteSpace(_store.WorkerUrl)) return;
        _syncing = true;
        try
        {
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            if (_store.SettingsSyncPending)
            {
                if (!await PushCloudSettingsAsync()) StatusText.Text = "● تنظیمات محلی ذخیره شد؛ همگام‌سازی تنظیمات ابری در انتظار اتصال است";
            }
            else
            {
                await PullCloudSettingsAsync(options);
            }
            string CloudStatus(Applicant a) => !a.CloudQueueEnabled ? "جدید" : a.Status switch { "در صف" => "در انتظار", "در حال پردازش" => "نیازمند بررسی", "نوبت ثبت شد" => "موفق", _ => a.Status };
            string LocalStatus(string s) => s switch { "در انتظار" => "در صف", "موفق" => "نوبت ثبت شد", _ => s };
            var payload = _store.Applicants.Where(a => a.Id.ToString() != _activeCloudClaimId).Select(a => new CloudApplicant
            {
                Id = a.Id.ToString(), FullName = a.Name, City = a.City, Phone = a.Phone, NationalId = a.NationalId,
                Notes = a.Note, Status = CloudStatus(a), FormData = GetFormDataForSync(a), CreatedAt = a.CreatedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                UpdatedAt = (a.UpdatedAt == default ? a.CreatedAt.ToUniversalTime() : a.UpdatedAt.ToUniversalTime()).ToString("O", CultureInfo.InvariantCulture)
            }).ToList();
            var deletedIdsSent = _store.DeletedApplicantIds.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var pushBatches = Math.Max((payload.Count + 1999) / 2000, (deletedIdsSent.Length + 1999) / 2000);
            for (var batch = 0; batch < pushBatches; batch++)
            {
                var itemBatch = payload.Skip(batch * 2000).Take(2000).ToArray();
                var deleteBatch = deletedIdsSent.Skip(batch * 2000).Take(2000).ToArray();
                using var push = new HttpRequestMessage(HttpMethod.Post, _store.WorkerUrl + "/api/agent/sync");
                push.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _agentToken);
                push.Content = JsonContent.Create(new { items = itemBatch, deletedIds = deleteBatch });
                using var pushed = await Http.SendAsync(push);
                if (!pushed.IsSuccessStatusCode) throw new HttpRequestException($"ارسال بخش {batch + 1} همگام‌سازی ابری ناموفق بود: {(int)pushed.StatusCode}");
            }

            using (var capabilityRequest = new HttpRequestMessage(HttpMethod.Get, _store.WorkerUrl + "/api/agent/health"))
            {
                capabilityRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _agentToken);
                using var capabilityResponse = await Http.SendAsync(capabilityRequest);
                if (capabilityResponse.IsSuccessStatusCode)
                {
                    using var capability = await capabilityResponse.Content.ReadFromJsonAsync<JsonDocument>(options);
                    var documentsReady = capability?.RootElement.TryGetProperty("documentStorageReady", out var ready) == true && ready.ValueKind == JsonValueKind.True;
                    if (documentsReady)
                    {
                        foreach (var pendingDocument in _store.Applicants.Where(a => a.CloudQueueEnabled && a.CloudDocumentUploadPending && a.Id.ToString() != _activeCloudClaimId && !string.IsNullOrWhiteSpace(a.DocumentPath) && File.Exists(a.DocumentPath)).ToArray())
                        {
                            try { await UploadCloudDocumentAsync(pendingDocument); }
                            catch (Exception uploadError) { StatusText.Text = "● بارگذاری مدرک در فضای ابری ناموفق؛ نسخه محلی حفظ شد: " + uploadError.Message; }
                        }
                    }
                }
            }

            var cloud = new CloudSyncResponse();
            var offset = 0;
            var deletedOffset = 0;
            for (var page = 0; page < 10000; page++)
            {
                using var pull = new HttpRequestMessage(HttpMethod.Get,
                    _store.WorkerUrl + $"/api/agent/sync?limit=1000&offset={offset}&deletedOffset={deletedOffset}");
                pull.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _agentToken);
                using var pulled = await Http.SendAsync(pull);
                if (!pulled.IsSuccessStatusCode) throw new HttpRequestException($"دریافت صفحه {page + 1} اطلاعات ابری ناموفق بود: {(int)pulled.StatusCode}");
                var pageData = await pulled.Content.ReadFromJsonAsync<CloudSyncResponse>(options) ?? new CloudSyncResponse();
                cloud.Items.AddRange(pageData.Items);
                cloud.DeletedIds.AddRange(pageData.DeletedIds);
                if (pageData.NextOffset is int nextOffset) offset = nextOffset;
                else offset = int.MaxValue;
                if (pageData.NextDeletedOffset is int nextDeletedOffset) deletedOffset = nextDeletedOffset;
                else deletedOffset = int.MaxValue;
                if (offset == int.MaxValue && deletedOffset == int.MaxValue) break;
            }
            var changed = false;
            if (deletedIdsSent.Length > 0)
            {
                var sent = deletedIdsSent.ToHashSet(StringComparer.OrdinalIgnoreCase);
                _store.DeletedApplicantIds.RemoveAll(id => sent.Contains(id));
                changed = true;
            }
            var deleted = cloud.DeletedIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (deleted.Count > 0) { var removed = _store.Applicants.RemoveAll(x => deleted.Contains(x.Id.ToString())); changed |= removed > 0; }
            foreach (var remote in cloud.Items)
            {
                if (!Guid.TryParse(remote.Id, out var id)) continue;
                var local = _store.Applicants.FirstOrDefault(x => x.Id == id);
                var remoteUpdated = DateTimeOffset.TryParse(remote.UpdatedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedUpdated) ? parsedUpdated : DateTimeOffset.TryParse(remote.CreatedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedCreatedForUpdate) ? parsedCreatedForUpdate : DateTimeOffset.UtcNow;
                if (local is null)
                {
                    local = new Applicant { Id = id, CreatedAt = DateTimeOffset.TryParse(remote.CreatedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedCreated) ? parsedCreated : DateTimeOffset.UtcNow };
                    _store.Applicants.Add(local);
                }
                local.CloudQueueEnabled = !string.Equals(remote.Status, "جدید", StringComparison.Ordinal);
                var remoteIsNewer = local.UpdatedAt < remoteUpdated;
                if (remoteIsNewer)
                {
                    local.Name = remote.FullName; local.City = remote.City; local.Phone = remote.Phone; local.NationalId = remote.NationalId;
                    local.Note = remote.Notes; if (local.CloudQueueEnabled) local.Status = LocalStatus(remote.Status); local.FormData = remote.FormData ?? new(StringComparer.OrdinalIgnoreCase);
                    local.UpdatedAt = remoteUpdated;
                    changed = true;
                }
                // A document upload changes applicant_documents, not applicants.updated_at.
                // Therefore it must be downloaded even when the applicant record itself is unchanged.
                if (!local.CloudDocumentUploadPending && !string.IsNullOrWhiteSpace(remote.DocumentKey)
                    && (!string.Equals(local.CloudDocumentKey, remote.DocumentKey, StringComparison.Ordinal) || string.IsNullOrWhiteSpace(local.DocumentPath) || !File.Exists(local.DocumentPath)))
                {
                    try
                    {
                        local.DocumentPath = await DownloadCloudDocumentAsync(id);
                        local.CloudDocumentKey = remote.DocumentKey;
                        local.FormData ??= new(StringComparer.OrdinalIgnoreCase);
                        local.FormData["document_ready"] = "true";
                        local.UpdatedAt = DateTimeOffset.UtcNow;
                        changed = true;
                    }
                    catch (Exception documentError)
                    {
                        local.FormData ??= new(StringComparer.OrdinalIgnoreCase);
                        local.FormData["document_ready"] = "false";
                        StatusText.Text = "● دریافت مدرک ابری ناموفق؛ پرونده تا دریافت مدرک وارد صف نمی‌شود: " + documentError.Message;
                    }
                }
                else if (string.IsNullOrWhiteSpace(remote.DocumentKey) && !string.IsNullOrWhiteSpace(local.CloudDocumentKey))
                {
                    local.CloudDocumentKey = "";
                    changed = true;
                }
            }
            if (changed) { SaveStore(); Refresh(); }
            var pendingDocumentCount = _store.Applicants.Count(a => a.CloudQueueEnabled && a.CloudDocumentUploadPending && !string.IsNullOrWhiteSpace(a.DocumentPath) && File.Exists(a.DocumentPath));
            StatusText.Text = pendingDocumentCount > 0
                ? $"● همگام‌سازی اطلاعات موفق؛ {cloud.Items.Count} پرونده | {pendingDocumentCount} مدرک فقط پس از اشتراک‌گذاری صریح ابری بارگذاری می‌شود"
                : $"● همگام‌سازی ابری موفق؛ {cloud.Items.Count} پرونده";
            if (showResult) MessageBox.Show($"همگام‌سازی دوطرفه انجام شد. تعداد پرونده‌های دریافتی: {cloud.Items.Count}", "PROGE", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            StatusText.Text = "● خطای همگام‌سازی ابری";
            if (showResult) MessageBox.Show($"همگام‌سازی انجام نشد: {ex.Message}", "PROGE", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { _syncing = false; }
    }

    private async Task UploadCloudDocumentAsync(Applicant applicant)
    {
        if (string.IsNullOrWhiteSpace(applicant.DocumentPath) || !File.Exists(applicant.DocumentPath))
            throw new FileNotFoundException("فایل مدرک محلی پیدا نشد.");
        var path = applicant.DocumentPath;
        var sourcePath = path.EndsWith(".dpapi", StringComparison.OrdinalIgnoreCase) ? path[..^6] : path;
        var extension = Path.GetExtension(sourcePath).ToLowerInvariant();
        var contentType = extension switch { ".pdf" => "application/pdf", ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", _ => "" };
        if (string.IsNullOrWhiteSpace(contentType)) throw new InvalidDataException("فرمت فایل برای بارگذاری ابری مجاز نیست.");
        var storedBytes = await File.ReadAllBytesAsync(path);
        var plainBytes = path.EndsWith(".dpapi", StringComparison.OrdinalIgnoreCase)
            ? ProtectedData.Unprotect(storedBytes, DocumentEntropy, DataProtectionScope.CurrentUser)
            : storedBytes;
        if (plainBytes.Length is 0 or > 10 * 1024 * 1024) throw new InvalidDataException("حجم فایل باید حداکثر ۱۰ مگابایت باشد.");
        using var request = new HttpRequestMessage(HttpMethod.Put, _store.WorkerUrl + "/api/agent/applicants/" + applicant.Id + "/document");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _agentToken);
        request.Headers.Add("X-File-Name", Uri.EscapeDataString(Path.GetFileName(sourcePath)));
        request.Content = new ByteArrayContent(plainBytes);
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        using var response = await Http.SendAsync(request);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"بارگذاری مدرک ابری ناموفق بود: {(int)response.StatusCode}");
        using var result = await response.Content.ReadFromJsonAsync<JsonDocument>() ?? throw new InvalidDataException("پاسخ بارگذاری مدرک خالی است.");
        applicant.CloudDocumentKey = result.RootElement.GetProperty("documentKey").GetString() ?? "";
        applicant.CloudDocumentUploadPending = false;
        SaveStore();
    }

    private async Task<string> DownloadCloudDocumentAsync(Guid applicantId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _store.WorkerUrl + "/api/agent/applicants/" + applicantId + "/document");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _agentToken);
        using var response = await Http.SendAsync(request);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"دریافت مدرک پرونده ناموفق بود: {(int)response.StatusCode}");
        var contentType = response.Content.Headers.ContentType?.MediaType ?? "";
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName ?? "";
        var extension = Path.GetExtension(fileName.Trim('"'));
        if (!new[] { ".pdf", ".jpg", ".jpeg", ".png" }.Contains(extension, StringComparer.OrdinalIgnoreCase))
            extension = contentType switch { "application/pdf" => ".pdf", "image/jpeg" => ".jpg", "image/png" => ".png", _ => ".bin" };
        var folder = Path.Combine(_directory, "attachments");
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, applicantId.ToString("N") + "_cloud" + extension + ".dpapi");
        var plainBytes = await response.Content.ReadAsByteArrayAsync();
        var protectedBytes = ProtectedData.Protect(plainBytes, DocumentEntropy, DataProtectionScope.CurrentUser);
        await File.WriteAllBytesAsync(target, protectedBytes);
        return target;
    }

    private async Task SendHeartbeatAsync()
    {
        if (string.IsNullOrWhiteSpace(_store.WorkerUrl) || string.IsNullOrWhiteSpace(_agentToken))
        {
            StatusText.Text = "● اتصال پنل تنظیم نشده";
            return;
        }
        try
        {
            var browsers = new Dictionary<string, bool>
            {
                ["Edge"] = Process.GetProcessesByName("msedge").Any(),
                ["Firefox"] = Process.GetProcessesByName("firefox").Any(),
                ["Chrome"] = Process.GetProcessesByName("chrome").Any(),
                ["Opera"] = Process.GetProcessesByName("opera").Any()
            };
            var payload = new
            {
                id = _store.AgentId,
                name = "PROGE Windows Agent",
                status = "online",
                details = new
                {
                    version = "1.1.0",
                    browsers,
                    browserDetails = GetBrowserDetails(),
                    localQueue = _store.Applicants.Count(a => a.Status == "در صف"),
                    lastHeartbeat = DateTimeOffset.Now
                }
            };
            using var request = new HttpRequestMessage(HttpMethod.Post, _store.WorkerUrl + "/api/agent/heartbeat");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _agentToken);
            request.Content = JsonContent.Create(payload);
            using var response = await Http.SendAsync(request);
            StatusText.Text = response.IsSuccessStatusCode
                ? "● اتصال پنل برقرار است"
                : $"● خطای اتصال پنل ({(int)response.StatusCode})";
        }
        catch { StatusText.Text = "● پنل وب در دسترس نیست"; }
    }


    private void CityInput_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateDocumentOptions();

    private void UpdateDocumentOptions()
    {
        if (DocumentKindInput is null) return;
        var selected = SelectedComboValue(DocumentKindInput);
        var options = SelectedCity() == "زاهدان"
            ? new[] { "خانوار پاسپورت" }
            : new[] { "خانوار پاسپورت", "امایش کارت", "سرشمېرنې ورقه", "داستوګنې پاسپورټ" };
        DocumentKindInput.Items.Clear();
        DocumentKindInput.Items.Add(new ComboBoxItem { Content = "انتخاب نوع مدرک" });
        foreach (var option in options) DocumentKindInput.Items.Add(new ComboBoxItem { Content = option });
        SetComboValue(DocumentKindInput, selected);
    }

    private static Dictionary<string, string> GetFormDataForSync(Applicant a) { var data = new Dictionary<string, string>(a.FormData ?? new(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase); data["document_ready"] = File.Exists(a.DocumentPath) ? "true" : "false"; return data; }

    private Dictionary<string, string> ReadNsiaFormData() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["name"] = NameInput.Text.Trim(), ["surname"] = SurnameInput.Text.Trim(), ["fathers_name"] = FatherNameInput.Text.Trim(),
        ["grandfathers_name"] = GrandFatherNameInput.Text.Trim(), ["mothers_name"] = MotherNameInput.Text.Trim(),
        ["date_of_birth"] = BirthDateInput.Text.Trim(), ["gender"] = SelectedComboValue(GenderInput),
        ["occupation"] = SelectedComboValue(OccupationInput), ["religion"] = ReligionInput.Text.Trim(),
        ["country"] = BirthCountryInput.Text.Trim(), ["province"] = BirthProvinceInput.Text.Trim(),
        ["city"] = BirthCityInput.Text.Trim(), ["duration_of_residence_abroad"] = ResidenceDurationInput.Text.Trim(),
        ["last_return_date_to_afghanistan"] = LastReturnDateInput.Text.Trim(), ["current_residenced"] = CurrentResidenceInput.Text.Trim(),
        ["Number_of_children"] = FamilyCountInput.Text.Trim(), ["Ch_names"] = FamilyNamesInput.Text.Trim(),
        ["marital_status"] = SelectedComboValue(MaritalStatusInput), ["mother_tongue"] = MotherTongueInput.Text.Trim(),
        ["thumbprint"] = EthnicityInput.Text.Trim(), ["email_address"] = EmailInput.Text.Trim(),
        ["post_address"] = PostalAddressInput.Text.Trim(), ["team"] = CityInput.SelectedIndex == 1 ? "team2" : "team3",
        ["team_detail"] = SelectedComboValue(DocumentKindInput), ["foreign_document_number"] = ForeignDocumentNumberInput.Text.Trim(),
        ["phone_number"] = PhoneInput.Text.Trim(), ["document_ready"] = File.Exists(_selectedDocumentPath) ? "true" : "false"
    };

    private static string SelectedComboValue(ComboBox combo) { var value=(combo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? ""; return value.StartsWith("انتخاب",StringComparison.OrdinalIgnoreCase) ? "" : value; }
    private static void SetComboValue(ComboBox combo, string? value)
    {
        var item = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(x => string.Equals(x.Content?.ToString(), value, StringComparison.OrdinalIgnoreCase));
        combo.SelectedItem = item ?? combo.Items.OfType<ComboBoxItem>().FirstOrDefault();
    }
    private void LoadNsiaFormData(Dictionary<string, string>? data)
    {
        data ??= new(StringComparer.OrdinalIgnoreCase);
        string V(string key) => data.TryGetValue(key, out var value) ? value : "";
        NameInput.Text=V("name"); SurnameInput.Text=V("surname"); FatherNameInput.Text=V("fathers_name"); GrandFatherNameInput.Text=V("grandfathers_name"); MotherNameInput.Text=V("mothers_name");
        BirthDateInput.Text=V("date_of_birth"); SetComboValue(GenderInput,V("gender")); SetComboValue(OccupationInput,V("occupation")); ReligionInput.Text=V("religion");
        BirthCountryInput.Text=V("country"); BirthProvinceInput.Text=V("province"); BirthCityInput.Text=V("city"); ResidenceDurationInput.Text=V("duration_of_residence_abroad");
        LastReturnDateInput.Text=V("last_return_date_to_afghanistan"); CurrentResidenceInput.Text=V("current_residenced"); FamilyCountInput.Text=V("Number_of_children");
        FamilyNamesInput.Text=V("Ch_names"); SetComboValue(MaritalStatusInput,V("marital_status")); MotherTongueInput.Text=V("mother_tongue"); EthnicityInput.Text=V("thumbprint");
        EmailInput.Text=V("email_address"); PostalAddressInput.Text=V("post_address"); SetComboValue(DocumentKindInput,V("team_detail")); ForeignDocumentNumberInput.Text=V("foreign_document_number");
    }
    private List<string> GetMissingNsiaFields(Applicant a)
    {
        var d=a.FormData ?? new(StringComparer.OrdinalIgnoreCase);
        var required=new Dictionary<string,string>{{"name","نام"},{"surname","تخلص"},{"fathers_name","نام پدر"},{"grandfathers_name","نام پدربزرگ"},{"mothers_name","نام مادر"},{"date_of_birth","تاریخ تولد"},{"gender","جنسیت"},{"occupation","شغل"},{"religion","دین"},{"country","کشور محل تولد"},{"province","ولایت تولد"},{"city","شهر تولد"},{"duration_of_residence_abroad","مدت اقامت خارج"},{"last_return_date_to_afghanistan","آخرین تاریخ ورود"},{"current_residenced","محل سکونت فعلی"},{"marital_status","وضعیت تأهل"},{"mother_tongue","زبان مادری"},{"thumbprint","قوم"},{"post_address","آدرس پستی"},{"team_detail","نوع مدرک خارجی"},{"foreign_document_number","شماره مدرک خارجی"}};
        var missing=required.Where(x=>!d.TryGetValue(x.Key,out var v)||string.IsNullOrWhiteSpace(v)).Select(x=>x.Value).ToList();
        if(string.IsNullOrWhiteSpace(a.Phone))missing.Add("شماره تماس");
        if(string.IsNullOrWhiteSpace(a.DocumentPath)||!File.Exists(a.DocumentPath))missing.Add("فایل تذکره/مدرک");
        if(d.TryGetValue("date_of_birth",out var birth)&&!string.IsNullOrWhiteSpace(birth)
            && (!Regex.IsMatch(birth, @"^(19\d{2}|20\d{2})/(0[1-9]|1[0-2])/(0[1-9]|[12]\d|3[01])$", RegexOptions.CultureInvariant)
                || !DateTime.TryParseExact(birth,"yyyy/MM/dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _)))
            missing.Add("تاریخ تولد باید مطابق اعتبارسنجی NSIA در قالب میلادی YYYY/MM/DD و بین سال‌های 1900 تا 2099 باشد");
        if(d.TryGetValue("last_return_date_to_afghanistan",out var returned)&&!string.IsNullOrWhiteSpace(returned)&&!DateTime.TryParseExact(returned,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _))missing.Add("فرمت آخرین تاریخ ورود YYYY-MM-DD");
        if(d.TryGetValue("Number_of_children",out var familyCount)&&!string.IsNullOrWhiteSpace(familyCount)&&(!int.TryParse(familyCount,out var count)||count<0))missing.Add("تعداد اعضای خانواده باید عدد صفر یا بیشتر باشد");
        if(d.TryGetValue("email_address",out var email)&&!string.IsNullOrWhiteSpace(email)&&!System.Net.Mail.MailAddress.TryCreate(email,out _))missing.Add("نشانی ایمیل معتبر نیست");
        return missing;
    }
    private void SelectDocument_Click(object sender,RoutedEventArgs e)
    {
        var dialog=new Microsoft.Win32.OpenFileDialog{Title="انتخاب تصویر یا PDF تذکره/مدرک",Filter="مدارک (*.pdf;*.jpg;*.jpeg;*.png)|*.pdf;*.jpg;*.jpeg;*.png|همه فایل‌ها (*.*)|*.*"};
        if(dialog.ShowDialog()!=true)return;
        try{var folder=Path.Combine(_directory,"attachments");Directory.CreateDirectory(folder);var id=_editingId?.ToString()??Guid.NewGuid().ToString("N");var target=Path.Combine(folder,id+"_"+Path.GetFileName(dialog.FileName)+".dpapi");var encrypted=ProtectedData.Protect(File.ReadAllBytes(dialog.FileName),DocumentEntropy,DataProtectionScope.CurrentUser);File.WriteAllBytes(target,encrypted);_selectedDocumentPath=target;_selectedDocumentChanged=true;DocumentPathText.Text=Path.GetFileName(target);FormMessage.Text="فایل مدرک در فضای محلی برنامه کپی شد.";}
        catch(Exception ex){MessageBox.Show("کپی فایل انجام نشد: "+ex.Message,"مدرک",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    private Dictionary<string,object> GetBrowserDetails()
    {
        var map=new Dictionary<string,string>{{"Edge","msedge"},{"Firefox","firefox"},{"Chrome","chrome"},{"Opera","opera"}};
        return map.ToDictionary(x=>x.Key,x=>{var p=Process.GetProcessesByName(x.Value);return (object)new{processCount=p.Length,windowCount=p.Count(v=>v.MainWindowHandle!=IntPtr.Zero),running=p.Length>0};});
    }
    private void UpdateLocalBrowserMonitor()
    {
        try{int Windows(string n)=>Process.GetProcessesByName(n).Count(p=>p.MainWindowHandle!=IntPtr.Zero);var counts=new[]{Windows("msedge"),Windows("firefox"),Windows("chrome"),Windows("opera")};BrowserStatus.Text=$"پایش خودکار هر ۵ ثانیه | پنجره‌های فعال: {counts.Sum() } | Edge {counts[0]} · Firefox {counts[1]} · Chrome {counts[2]} · Opera {counts[3]}";}
        catch{BrowserStatus.Text="پایش مرورگرها موقتاً در دسترس نیست.";}
    }

    private void ImportCsv_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "انتخاب فایل CSV خروجی Excel",
            Filter = "Excel Workbook (*.xlsx)|*.xlsx|CSV UTF-8 (*.csv)|*.csv|All files (*.*)|*.*",
            Multiselect = false
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var rows = Path.GetExtension(dialog.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase)
                ? ParseXlsx(dialog.FileName)
                : ParseCsv(File.ReadAllText(dialog.FileName, Encoding.UTF8).TrimStart('\uFEFF'));
            if (rows.Count < 2) throw new InvalidDataException("فایل باید شامل سرستون و حداقل یک ردیف باشد.");
            var headers = rows[0].Select(x => x.Trim().ToLowerInvariant()).ToList();
            int Find(params string[] names) => headers.FindIndex(h => names.Contains(h));
            var nameCol = Find("نام", "نام و نام خانوادگی", "name", "fullname", "fullname");
            if (nameCol < 0) throw new InvalidDataException("ستون نام یا fullName پیدا نشد.");
            var phoneCol = Find("تلفن", "شماره تماس", "phone");
            var nationalIdCol = Find("کد ملی", "شناسه", "nationalid", "national_id");
            var cityCol = Find("شهر", "city");
            var noteCol = Find("یادداشت", "یادداشت پرونده", "notes", "note");
            var formColumns = new Dictionary<string, int>
            {
                ["name"] = Find("name", "given_name", "نام"), ["surname"] = Find("surname", "تخلص"), ["fathers_name"] = Find("fathers_name", "father_name", "نام پدر"),
                ["grandfathers_name"] = Find("grandfathers_name", "grandfather_name", "نام پدربزرگ"),
                ["mothers_name"] = Find("mothers_name", "mother_name", "نام مادر"),
                ["date_of_birth"] = Find("date_of_birth", "birth_date", "تاریخ تولد"),
                ["gender"] = Find("gender", "جنسیت"), ["occupation"] = Find("occupation", "job", "شغل"),
                ["religion"] = Find("religion", "دین"), ["country"] = Find("country", "birth_country", "کشور تولد"),
                ["province"] = Find("province", "birth_province", "ولایت تولد"),
                ["city"] = Find("birth_city", "birthplace_city", "شهر تولد", "ولسوالی تولد"),
                ["duration_of_residence_abroad"] = Find("duration_of_residence_abroad", "residence_duration", "مدت اقامت خارج"),
                ["last_return_date_to_afghanistan"] = Find("last_return_date_to_afghanistan", "last_return_date", "آخرین تاریخ ورود"),
                ["current_residenced"] = Find("current_residenced", "current_residence", "محل سکونت فعلی"),
                ["Number_of_children"] = Find("number_of_children", "family_count", "تعداد اعضای خانواده"),
                ["Ch_names"] = Find("ch_names", "family_names", "نام اعضای خانواده"),
                ["marital_status"] = Find("marital_status", "maritalstatus", "وضعیت تأهل"),
                ["mother_tongue"] = Find("mother_tongue", "زبان مادری"), ["thumbprint"] = Find("thumbprint", "ethnicity", "قوم"),
                ["phone_number"] = Find("phone_number", "شماره تماس", "تلفن"), ["email_address"] = Find("email_address", "email", "ایمیل"),
                ["post_address"] = Find("post_address", "postal_address", "آدرس پستی"),
                ["team_detail"] = Find("team_detail", "team1_detail", "team2_detail", "team3_detail", "team4_detail", "team5_detail", "document_type", "نوع مدرک خارجی"),
                ["foreign_document_number"] = Find("foreign_document_number", "foreign_number", "شماره مدرک خارجی")
            };
            var added = 0;
            foreach (var row in rows.Skip(1))
            {
                string Value(int index) => index >= 0 && index < row.Count ? row[index].Trim() : "";
                var name = Value(nameCol);
                if (name.Length < 2) continue;
                var phone = Value(phoneCol);
                if (_store.Applicants.Any(x => x.Name == name && x.Phone == phone)) continue;
                var city = Value(cityCol);
                var importedFormData = formColumns.Where(pair => pair.Value >= 0).ToDictionary(pair => pair.Key, pair => Value(pair.Value), StringComparer.OrdinalIgnoreCase);
                importedFormData.TryGetValue("surname", out var importedSurname);
                _store.Applicants.Add(new Applicant
                {
                    Name = string.Join(" ", new[] { name, importedSurname ?? "" }.Where(value => !string.IsNullOrWhiteSpace(value))),
                    Phone = phone,
                    NationalId = Value(nationalIdCol),
                    City = city == "زاهدان" ? "زاهدان" : "مشهد",
                    Note = Value(noteCol),
                    FormData = importedFormData,
                    CreatedAt = DateTimeOffset.UtcNow.AddTicks(added++),
                    UpdatedAt = DateTimeOffset.UtcNow
                });
            }
            SaveStore();
            Refresh();
            ScheduleCloudSync();
            FormMessage.Text = $"ورود فایل انجام شد؛ {added} پرونده جدید اضافه شد.";
        }
        catch (Exception ex) { MessageBox.Show($"ورود فایل ناموفق بود: {ex.Message}", "ورود CSV", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private static List<List<string>> ParseXlsx(string path)
    {
        XNamespace main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace packageRel = "http://schemas.openxmlformats.org/package/2006/relationships";
        using var archive = ZipFile.OpenRead(path);
        XDocument Load(string entryName)
        {
            var entry = archive.GetEntry(entryName) ?? throw new InvalidDataException($"بخش {entryName} در فایل Excel پیدا نشد.");
            using var stream = entry.Open();
            return XDocument.Load(stream);
        }
        var workbook = Load("xl/workbook.xml");
        var firstSheet = workbook.Root?.Element(main + "sheets")?.Elements(main + "sheet").FirstOrDefault()
            ?? throw new InvalidDataException("کاربرگ خالی است.");
        var relationId = (string?)firstSheet.Attribute(rel + "id") ?? throw new InvalidDataException("مسیر کاربرگ معتبر نیست.");
        var relationships = Load("xl/_rels/workbook.xml.rels");
        var target = (string?)relationships.Root?.Elements(packageRel + "Relationship")
            .FirstOrDefault(x => (string?)x.Attribute("Id") == relationId)?.Attribute("Target")
            ?? throw new InvalidDataException("فایل داده کاربرگ پیدا نشد.");
        var sheetPath = target.StartsWith("/", StringComparison.Ordinal) ? target.TrimStart('/') : "xl/" + target.TrimStart('/');
        var sheet = Load(sheetPath);
        var shared = new List<string>();
        var sharedEntry = archive.GetEntry("xl/sharedStrings.xml");
        if (sharedEntry is not null)
        {
            using var stream = sharedEntry.Open();
            var sharedDoc = XDocument.Load(stream);
            shared = sharedDoc.Root?.Elements(main + "si")
                .Select(si => string.Concat(si.Descendants(main + "t").Select(t => t.Value))).ToList() ?? [];
        }
        static int ColumnIndex(string reference)
        {
            var value = 0;
            foreach (var ch in reference.TakeWhile(char.IsLetter)) value = value * 26 + char.ToUpperInvariant(ch) - 'A' + 1;
            return Math.Max(0, value - 1);
        }
        var rows = new List<List<string>>();
        foreach (var rowElement in sheet.Descendants(main + "row"))
        {
            var cells = new SortedDictionary<int, string>();
            foreach (var cell in rowElement.Elements(main + "c"))
            {
                var reference = (string?)cell.Attribute("r") ?? "";
                var index = ColumnIndex(reference);
                var type = (string?)cell.Attribute("t") ?? "";
                var value = cell.Element(main + "v")?.Value ?? "";
                if (type == "s" && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var sharedIndex) && sharedIndex >= 0 && sharedIndex < shared.Count)
                    value = shared[sharedIndex];
                else if (type == "inlineStr") value = string.Concat(cell.Descendants(main + "t").Select(t => t.Value));
                cells[index] = value;
            }
            if (cells.Count == 0) continue;
            var values = Enumerable.Repeat("", cells.Keys.Max() + 1).ToList();
            foreach (var pair in cells) values[pair.Key] = pair.Value;
            rows.Add(values);
        }
        return rows;
    }

    private static List<List<string>> ParseCsv(string text)
    {
        var firstLine = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        var delimiter = firstLine.Count(c => c == ',') >= firstLine.Count(c => c == ';') ? ',' : ';';
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '"' && quoted && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
            else if (ch == '"') quoted = !quoted;
            else if (ch == delimiter && !quoted) { row.Add(cell.ToString()); cell.Clear(); }
            else if ((ch == '\r' || ch == '\n') && !quoted)
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(cell.ToString()); cell.Clear();
                if (row.Any(x => !string.IsNullOrWhiteSpace(x))) rows.Add(row);
                row = [];
            }
            else cell.Append(ch);
        }
        row.Add(cell.ToString());
        if (row.Any(x => !string.IsNullOrWhiteSpace(x))) rows.Add(row);
        if (quoted) throw new InvalidDataException("علامت نقل‌قول در فایل CSV بسته نشده است.");
        return rows;
    }

    private void ExportCsv_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { FileName = "PROGE-applicants.csv", Filter = "CSV UTF-8 (*.csv)|*.csv" };
        if (dialog.ShowDialog() != true) return;
        static string Escape(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        var fields = new[] { "name", "surname", "fathers_name", "grandfathers_name", "mothers_name", "date_of_birth", "gender", "occupation", "religion", "country", "province", "city", "duration_of_residence_abroad", "last_return_date_to_afghanistan", "current_residenced", "Number_of_children", "Ch_names", "marital_status", "mother_tongue", "thumbprint", "phone_number", "email_address", "post_address", "team_detail", "foreign_document_number" };
        var headers = new[] { "نام و نام خانوادگی", "شماره تماس", "شناسه", "شهر نوبت", "وضعیت", "یادداشت", "تاریخ ثبت" }.Concat(fields).ToArray();
        var lines = new List<string> { string.Join(",", headers.Select(Escape)) };
        lines.AddRange(_store.Applicants.OrderBy(x => x.CreatedAt).Select(a =>
            string.Join(",", new[] { a.Name, a.Phone, a.NationalId, a.City, a.Status, a.Note, a.CreatedAt.ToString("O") }.Concat(fields.Select(k => a.FormData.TryGetValue(k, out var value) ? value : "")).Select(Escape))));
        File.WriteAllText(dialog.FileName, "\uFEFF" + string.Join("\r\n", lines), new UTF8Encoding(true));
        FormMessage.Text = "خروجی CSV ذخیره شد.";
    }
}
