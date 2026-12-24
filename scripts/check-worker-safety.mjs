import { readFileSync } from "node:fs";
import assert from "node:assert/strict";

const worker = readFileSync("web/worker.js", "utf8");
const panel = readFileSync("web/index.html", "utf8");
const desktop = readFileSync("desktop/MainWindow.xaml.cs", "utf8");
const xaml = readFileSync("desktop/MainWindow.xaml", "utf8");
const receipt = readFileSync("desktop/ReceiptExporter.cs", "utf8");

const syncStart = worker.indexOf('if(p==="/api/agent/sync"&&req.method==="POST")');
const syncEnd = worker.indexOf('if(p==="/api/agent/heartbeat"', syncStart);
assert(syncStart >= 0 && syncEnd > syncStart, "Agent sync route not found.");
const syncRoute = worker.slice(syncStart, syncEnd);
assert(syncRoute.includes("activeDelete"), "Sync tombstones must protect active leases.");
assert(syncRoute.includes("applicants.claimed_by IS NULL"), "Sync upsert must check claim ownership.");
assert(!syncRoute.includes("claimed_by=NULL"), "Sync upsert must never clear active claim ownership.");

const claimStart = worker.indexOf('if(p==="/api/agent/claim"&&req.method==="POST")');
const claimEnd = worker.indexOf('if(p==="/api/agent/renew"', claimStart);
assert(claimStart >= 0 && claimEnd > claimStart, "Atomic claim route not found.");
const claimRoute = worker.slice(claimStart, claimEnd);
assert(claimRoute.includes("applicant_documents"), "Cloud claim must require an uploaded R2 document.");
assert(claimRoute.includes("documentKey"), "Claim response must include the exact R2 document key.");
assert(claimRoute.includes("cityFilter") && claimRoute.includes("city=?"), "Claim API must support city-specific priority.");
assert(claimRoute.includes("status='نیازمند بررسی'"), "Expired claims must move to manual review.");
const claimSelector = claimRoute.slice(claimRoute.indexOf("WHERE id=(SELECT"));
assert(claimSelector.includes("status='در انتظار'") && !claimSelector.includes("status='در حال پردازش' AND lease_until IS NOT NULL"), "Expired/uncertain claims must not be auto-retried.");
assert(syncRoute.includes('if(status==="در حال پردازش")status="نیازمند بررسی"'), "Unowned processing status must not be reintroduced by sync.");
assert(syncRoute.includes("applicants.status IN ('جدید','نیازمند بررسی','خطا','متوقف')"), "Explicit requeue after operator review must work despite clock skew.");

assert(worker.includes('if(p==="/api/agent/settings"&&req.method==="GET")'), "Agent settings GET route missing.");
assert(worker.includes('if(p==="/api/agent/settings"&&req.method==="PUT")'), "Agent settings PUT route missing.");
assert(worker.includes('if(p==="/api/agent/health"&&req.method==="GET")'), "Agent health route missing.");
assert(worker.includes("agentDocUploadMatch") && worker.includes('req.method==="PUT"'), "Agent document upload route missing.");
assert(worker.includes("validateApplicantData"), "Server-side applicant validation missing.");
assert(worker.includes("lease_until>=?"), "Expired leases must not be renewed or completed.");

assert(desktop.includes("_store.AgentId"), "Desktop must use a unique persisted Agent ID.");
assert(desktop.includes("Environment.SpecialFolder.MyDocuments") && desktop.includes('"PROGE"'), "Desktop data root must be on the local Windows Documents folder.");
assert(desktop.includes("MigrateLegacyLocalData()") && desktop.includes("TryGetMigratedLocalPath"), "Existing LocalAppData records and attachment paths must migrate safely.");
assert(desktop.includes("OpenLocalDataFolder_Click") && xaml.includes('Click="OpenLocalDataFolder_Click"'), "Users must be able to open the local Windows data folder.");
assert(desktop.includes('Path.Combine(_directory, "attachments")') && desktop.includes('Path.Combine(_directory, "Receipts")'), "Applicant attachments and receipts must remain under the local Windows data root.");
assert(!desktop.includes('"desktop-main"'), "A fixed shared Agent ID must not remain.");
assert(desktop.includes("ActiveCloudClaimId") && desktop.includes("RecoverActiveCloudClaimAsync"), "Cloud claim recovery must persist across restarts.");
assert(desktop.includes("CloudDocumentUploadPending") && desktop.includes("UploadCloudDocumentAsync"), "Local attachments must be queued for private cloud upload.");
assert(desktop.includes("CloudQueueEnabled") && desktop.includes("QueueToCloud_Click"), "Local-only applicants must be explicitly published before cloud claim.");
assert(desktop.includes("if (local.CloudQueueEnabled) local.Status = LocalStatus(remote.Status)"), "Cloud-only status must not overwrite local-only queue state.");
assert(desktop.includes("ClaimNextCloudApplicantAsync(false, cloudCandidate.City)"), "Automatic claim must respect the city currently eligible for scheduling.");
assert(xaml.includes('Click="QueueToCloud_Click"'), "Cloud queue opt-in button missing.");
assert(desktop.includes("DownloadCloudDocumentAsync(claimedId)"), "Claimed cloud document must be downloaded directly before entering the local queue.");
assert(desktop.includes("/api/agent/settings"), "Desktop settings must use Agent-authenticated endpoints.");
assert(desktop.includes("ZahedanImmediate") && desktop.includes("IsCityScheduleDue"), "Immediate Zahedan scheduling must be wired into the local scheduler.");
assert(panel.includes('name="zahedanImmediate"') && worker.includes("zahedanImmediate"), "Immediate Zahedan setting must be shared through the web panel and Worker API.");

for (const field of ["surname","fathers_name","grandfathers_name","mothers_name","date_of_birth","gender","occupation","religion","country","province","city","duration_of_residence_abroad","last_return_date_to_afghanistan","current_residenced","marital_status","mother_tongue","thumbprint","post_address","team_detail","foreign_document_number"]) {
  assert(panel.includes('required data-nsia="' + field + '"'), "Required NSIA field missing: " + field);
}
assert(xaml.includes('x:Name="EdgeXInput"') && xaml.includes('x:Name="FirefoxXInput"') && xaml.includes('x:Name="ChromeXInput"') && xaml.includes('x:Name="OperaXInput"'), "Four browser layout controls missing.");
assert(desktop.includes("ArrangeAllBrowsers_Click"), "Apply-browser-layout action missing.");
assert(desktop.includes("startInfo.ArgumentList.Add(AppointmentFormUrl)"), "External browser buttons must open the NSIA appointment URL.");
assert(receipt.includes('("تعداد اعضای خانواده", get("Number_of_children"))'), "Receipt HTML/JPG must include family size.");
assert(receipt.includes("TextAlignment alignment, double maxHeight = 180") && receipt.includes("TextAlignment.Right, 50"), "Receipt JPG values must be height-limited to avoid row overlap.");

process.stdout.write("PROGE safety invariants verified.\n");
