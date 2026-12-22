using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Net.Http;
using System.Net.Http.Json;
using System.Windows.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PROGE;

public sealed class Applicant
{
 public Guid Id { get; set; } = Guid.NewGuid();
 public string Name { get; set; } = "";
 public string Phone { get; set; } = "";
 public string City { get; set; } = "مشهد";
 public string Note { get; set; } = "";
 public string Status { get; set; } = "جدید";

}
public sealed class Store
{
 public List<Applicant> Applicants { get; set; } = [];
 public string Schedule { get; set; } = "08:00";
 public int RetryMinutes { get; set; } = 3;
 public bool AutoQueue { get; set; } = true;
 public string WorkerUrl { get; set; } = "https://proge-web.proge-portal.workers.dev";
}
public partial class MainWindow : Window
{
 private readonly string _file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PROGE","data.json");
 private Store _store = new();
 private string _agentToken = "";
 private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(8) };
 private readonly DispatcherTimer _agentTimer = new() { Interval = TimeSpan.FromSeconds(15) };
 private ObservableCollection<Applicant> _all = [];
 private ObservableCollection<Applicant> _queue = [];
 public MainWindow()
 {
  InitializeComponent(); LoadStore(); Refresh();
  ScheduleInput.Text=_store.Schedule; RetryInput.Text=_store.RetryMinutes.ToString(); AutoQueueCheck.IsChecked=_store.AutoQueue; WorkerUrlInput.Text=_store.WorkerUrl;
  _agentTimer.Tick += async (_,_) => await SendHeartbeatAsync(); _agentTimer.Start();
 }
 private void LoadStore(){try{if(File.Exists(_file))_store=JsonSerializer.Deserialize<Store>(File.ReadAllText(_file))??new();}catch{_store=new();}}
 private void SaveStore(){Directory.CreateDirectory(Path.GetDirectoryName(_file)!);File.WriteAllText(_file,JsonSerializer.Serialize(_store,new JsonSerializerOptions{WriteIndented=true}));}
 private void Refresh(){_all=new(_store.Applicants);_queue=new(_store.Applicants.Where(x=>x.Status=="در صف"));ApplicantsGrid.ItemsSource=_all;QueueGrid.ItemsSource=_queue;if(_queue.Count>0)QueueGrid.SelectedIndex=0;TotalCount.Text=_store.Applicants.Count.ToString();QueueCount.Text=_queue.Count.ToString();DoneCount.Text=_store.Applicants.Count(x=>x.Status=="نوبت ثبت شد").ToString();ErrorCount.Text="0";}
 private void Navigate_Click(object sender,RoutedEventArgs e){var tag=(string)((Button)sender).Tag;ShowPage(tag);}
 private void ShowPage(string tag){Dashboard.Visibility=tag=="Dashboard"?Visibility.Visible:Visibility.Collapsed;Applicants.Visibility=tag=="Applicants"?Visibility.Visible:Visibility.Collapsed;Queue.Visibility=tag=="Queue"?Visibility.Visible:Visibility.Collapsed;Monitor.Visibility=tag=="Monitor"?Visibility.Visible:Visibility.Collapsed;Settings.Visibility=tag=="Settings"?Visibility.Visible:Visibility.Collapsed;PageTitle.Text=tag switch{"Dashboard"=>"داشبورد","Applicants"=>"مدیریت متقاضیان","Queue"=>"صف نوبت","Monitor"=>"پایش مرورگرها",_=>"تنظیمات"};}
 private void AddApplicant_Click(object s,RoutedEventArgs e)=>ShowPage("Applicants");
 private void Queue_Click(object s,RoutedEventArgs e)=>ShowPage("Queue");
 private void Monitor_Click(object s,RoutedEventArgs e)=>ShowPage("Monitor");
 private void SaveApplicant_Click(object s,RoutedEventArgs e){var name=NameInput.Text.Trim();if(name.Length<2){MessageBox.Show("نام متقاضی را وارد کنید.");return;}var a=new Applicant{Name=name,Phone=PhoneInput.Text.Trim(),City=(CityInput.SelectedItem as ComboBoxItem)?.Content?.ToString()??"مشهد",Note=NoteInput.Text.Trim()};_store.Applicants.Add(a);SaveStore();NameInput.Clear();PhoneInput.Clear();NoteInput.Clear();Refresh();}
 private Applicant? SelectedApplicant=>ApplicantsGrid.SelectedItem as Applicant;
 private void Enqueue_Click(object s,RoutedEventArgs e){if(SelectedApplicant is not{} a){MessageBox.Show("ابتدا متقاضی را انتخاب کنید.");return;}if(a.Status=="در صف"){MessageBox.Show("این پرونده از قبل در صف است.");return;}a.Status="در صف";SaveStore();Refresh();}
 private void Complete_Click(object s,RoutedEventArgs e){if(QueueGrid.SelectedItem is not Applicant a){MessageBox.Show("پرونده‌ای از صف انتخاب کنید.");return;}if(MessageBox.Show($"ثبت موفق نوبت برای «{a.Name}» را تأیید می‌کنید؟","تأیید اپراتور",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;a.Status="نوبت ثبت شد";SaveStore();Refresh();}
 private void RemoveQueue_Click(object s,RoutedEventArgs e){if(QueueGrid.SelectedItem is not Applicant a)return;a.Status="متوقف";SaveStore();Refresh();}
 private void Browser_Click(object s,RoutedEventArgs e){var exe=(string)((Button)s).Tag;try{Process.Start(new ProcessStartInfo(exe){UseShellExecute=true});BrowserStatus.Text=$"درخواست اجرای {exe} ارسال شد.";}catch{BrowserStatus.Text=$"مرورگر {exe} نصب نیست یا در PATH قرار ندارد.";}}
 private async void SaveSettings_Click(object s,RoutedEventArgs e){if(!TimeSpan.TryParse(ScheduleInput.Text,out _)){MessageBox.Show("ساعت را به شکل 08:00 وارد کنید.");return;}if(!int.TryParse(RetryInput.Text,out var minutes)||minutes<1||minutes>60){MessageBox.Show("فاصله بررسی باید بین ۱ تا ۶۰ دقیقه باشد.");return;}_store.Schedule=ScheduleInput.Text;_store.RetryMinutes=minutes;_store.AutoQueue=AutoQueueCheck.IsChecked==true;_store.WorkerUrl=WorkerUrlInput.Text.Trim().TrimEnd('/');_agentToken=AgentTokenInput.Password.Trim();SaveStore();await SendHeartbeatAsync();MessageBox.Show("تنظیمات ذخیره شد.");}
 private async Task SendHeartbeatAsync()
 {
  if(string.IsNullOrWhiteSpace(_store.WorkerUrl)||string.IsNullOrWhiteSpace(_agentToken)) { StatusText.Text="● پنل وب متصل نیست"; return; }
  try
  {
   var browsers=new Dictionary<string,bool>
   {
    ["Edge"]=Process.GetProcessesByName("msedge").Length>0,
    ["Firefox"]=Process.GetProcessesByName("firefox").Length>0,
    ["Chrome"]=Process.GetProcessesByName("chrome").Length>0,
    ["Opera"]=Process.GetProcessesByName("opera").Length>0
   };
   var payload=new { id="desktop-main",name="PROGE Windows Agent",status="online",details=new { version="1.0.1",browsers,localQueue=_store.Applicants.Count(a=>a.Status=="در صف"),lastHeartbeat=DateTimeOffset.Now } };
   using var request=new HttpRequestMessage(HttpMethod.Post,_store.WorkerUrl+"/api/agent/heartbeat");
   request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",_agentToken);
   request.Content=JsonContent.Create(payload);
   using var response=await _http.SendAsync(request);
   if(response.IsSuccessStatusCode)StatusText.Text="● پنل وب متصل";
   else StatusText.Text="● خطای اتصال پنل ("+(int)response.StatusCode+")";
  }
  catch { StatusText.Text="● پنل وب در دسترس نیست"; }
 }
}