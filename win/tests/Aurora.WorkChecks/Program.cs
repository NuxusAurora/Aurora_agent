using System.Net;
using System.Text.Json;
using Aurora.Work;
using Aurora.Tools;
using ClearDesk.Core;
using ClearDesk.GatewayProtocol;
using ClearDesk.Desktop;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using Microsoft.Extensions.DependencyInjection;

var root = Path.GetFullPath(args.Single()); Directory.CreateDirectory(root);
var checks = new List<string>();
void Check(bool value, string message) { if (!value) throw new Exception(message); checks.Add(message); Console.WriteLine("PASS " + message); }
void Reject(Action action, string message) { try { action(); } catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or InvalidOperationException) { Check(true, message); return; } throw new Exception(message); }
string Json(object value) => JsonSerializer.Serialize(value);
var data = Path.Combine(root, "data"); var work = new WorkWorkspace(data); var taskId = Guid.NewGuid().ToString("N");
var approved = true; var approvals = 0;
using var runtime = new NativeToolRuntime(data, (_, _) => { approvals++; return Task.FromResult(approved); }, work: work);
runtime.BindWork(taskId, "制作报告、工作簿和演示文稿", true);
LocalToolCall Call(string name, object value) => new(Guid.NewGuid().ToString("N"), name, Json(value));
async Task<LocalToolResult> Run(string name, object value) => await runtime.ExecuteAsync("制作报告、工作簿和演示文稿", Call(name, value), default);
var definition = new { summary = "季度业务报告", stages = new[] { "核对资料", "制作成果", "检查交付" }, deliverables = new[] {
    new { name = "季度报告", format = "docx", required_text = new[] { "季度业务报告", "数据来源" } },
    new { name = "业务数据", format = "xlsx", required_text = new[] { "数据", "SUM" } },
    new { name = "季度演示", format = "pptx", required_text = new[] { "季度业务报告", "下一步" } } } };
Check((await Run("work_define", new { definition = Json(definition) })).Success, "Pro persists original goal and three deliverables");
Reject(work.RequireCompletion, "no files cannot complete task");
Check(!(await Run("work_define", new { definition = Json(definition) })).Success, "model cannot silently replace original acceptance requirements");
var word = new { title = "季度业务报告", blocks = new object[] { new { kind = "paragraph", text = "本报告使用验收样本，说明季度销售表现。" }, new { kind = "heading", text = "数据来源" },
    new { kind = "table", rows = new[] { new[] { "月份", "销售额" }, new[] { "一月", "1200" }, new[] { "二月", "1800" } } },
    new { kind = "paragraph", text = "结论：二月销售额比一月增加600。" } } };
var excel = new { title = "业务数据", sheets = new[] { new { name = "数据", rows = new object[][] { ["月份", "销售额"], ["一月", 1200], ["二月", 1800], ["合计", null!] },
    cells = new[] { new { address = "B4", formula = "SUM(B2:B3)", number_format = "#,##0" } },
    charts = new[] { new { title = "月销售额", categories = "A2:A3", values = "B2:B3" } } } } };
var ppt = new { title = "季度业务报告", slides = new object[] { new { title = "季度业务报告", paragraphs = new[] { "验收样本", "两个月销售额合计3000" }, notes = "来源：本地验收工作簿" },
    new { title = "月度销售", rows = new[] { new[] { "月份", "销售额" }, new[] { "一月", "1200" }, new[] { "二月", "1800" } } },
    new { title = "下一步", paragraphs = new[] { "持续跟踪月度销售数据", "按实际结果更新报告" } } } };
foreach (var (name, file, content) in new[] { ("季度报告", "report.docx", Json(word)), ("业务数据", "data.xlsx", Json(excel)), ("季度演示", "deck.pptx", Json(ppt)) })
{
    var result = await Run("create_office", new { name, file_name = file, content });
    Check(result.Success, "real Office creation " + file + ": " + result.Output);
}
Check(approvals == 0, "workspace generation does not ask for external approval");
var artifacts = work.Snapshot!.Artifacts;
using (var book = new XLWorkbook(work.ArtifactPath(artifacts[1].Id))) Check(book.Worksheet("数据").Cell("B4").GetDouble() == 3000 && book.Worksheet("数据").Cell("B4").HasFormula, "Excel saves actual calculated 3000 with editable formula");
using (var book = SpreadsheetDocument.Open(work.ArtifactPath(artifacts[1].Id), false)) Check(book.WorkbookPart!.WorksheetParts.Single().DrawingsPart!.ChartParts.Any(), "Excel includes editable native chart");
using (var deck = PresentationDocument.Open(work.ArtifactPath(artifacts[2].Id), false)) Check(deck.PresentationPart!.SlideParts.Count() == 3 && deck.PresentationPart.SlideParts.Any(s => s.NotesSlidePart is not null), "PPT has three editable slides and source notes");
foreach (var artifact in artifacts)
{
    Check((await Run("inspect_artifact", new { artifact = artifact.Id, start = 0, count = 80 })).Success, "read actual " + artifact.Format);
    Check((await Run("review_artifact", new { artifact = artifact.Id })).Success, "content/schema review actual " + artifact.Format);
    Check(work.Preview(artifact.Id).Contains("内容预览") && !work.Snapshot!.Artifacts.Single(a => a.Id == artifact.Id).LayoutVerified, "content preview does not claim Office layout verification " + artifact.Format);
}
Reject(work.RequireCompletion, "unfinished stages block success even with files");
for (var stage = 0; stage < 3; stage++) await Run("work_stage", new { stage, status = "done", note = "实测完成" });
work.RequireCompletion(); work.SetStatus("completed"); Check(work.Snapshot!.Status == "completed", "complete task requires stages, all formats and actual file review");
var original = OfficeEngine.Hash(work.ArtifactPath(artifacts[0].Id));
Check((await Run("edit_office", new { path = work.ArtifactPath(artifacts[0].Id), name = "季度报告", file_name = "report.docx", content = Json(new { replace = new[] { new { old_text = "增加600", new_text = "增长600元" } } }) })).Success, "Word unique edit creates new version");
Check(work.Snapshot!.Artifacts.Length == 4 && OfficeEngine.Hash(work.ArtifactPath(artifacts[0].Id)) == original, "version edit preserves original file");
Reject(work.RequireCompletion, "new version requires renewed review");
var modified = work.Snapshot.Artifacts.Last();
await Run("review_artifact", new { artifact = modified.Id });
Check((await Run("edit_office", new { path = work.ArtifactPath(artifacts[1].Id), name = "业务数据", file_name = "data.xlsx", content = Json(new { sheets = new[] { new { sheet = "数据", cells = new[] { new { address = "B2", value = 1400 } } } } }) })).Success, "Excel edits only selected cell into a new version");
var updatedSheet = work.Snapshot!.Artifacts.Last();
using (var editedBook = new XLWorkbook(work.ArtifactPath(updatedSheet.Id))) Check(editedBook.Worksheet("数据").Cell("B4").GetDouble() == 3200 && editedBook.Worksheet("数据").Cell("A3").GetString() == "二月", "Excel recalculates dependent formulas while preserving unrelated cells");
using (var editedSheet = SpreadsheetDocument.Open(work.ArtifactPath(updatedSheet.Id), false)) Check(editedSheet.WorkbookPart!.WorksheetParts.Single().DrawingsPart!.ChartParts.Any(), "Excel edit preserves native chart");
Check((await Run("edit_office", new { path = work.ArtifactPath(artifacts[2].Id), name = "季度演示", file_name = "deck.pptx", content = Json(new { replace = new[] { new { old_text = "按实际结果更新报告", new_text = "核对实际结果后更新报告" } } }) })).Success, "PPT edits unique paragraph into a new version");
var updatedSlide = work.Snapshot!.Artifacts.Last();
Check(work.ReadSource(work.ArtifactPath(updatedSlide.Id), 0, 80).Contains("核对实际结果后") && work.ReadSource(work.ArtifactPath(updatedSlide.Id), 0, 80).Contains("月度销售"), "PPT edit preserves other slides and tables");
await Run("review_artifact", new { artifact = updatedSheet.Id }); await Run("review_artifact", new { artifact = updatedSlide.Id });
var restoredGoal = work.Snapshot!.Goal;
var reloaded = new WorkWorkspace(data); reloaded.Bind(taskId, restoredGoal); Check(reloaded.Snapshot!.Artifacts.Length == 6, "restart restores versions and actual outcomes");
var snapshot = reloaded.Snapshot!; snapshot.Stages[0] = new("伪造"); Check(reloaded.Snapshot!.Stages[0].Name != "伪造", "UI snapshots cannot mutate stored task");
var outside = Path.Combine(root, "exports"); Directory.CreateDirectory(outside);
approved = false;
Check(!(await Run("export_artifact", new { artifact = modified.Id, path = Path.Combine(outside, "report.docx") })).Success && !File.Exists(Path.Combine(outside, "report.docx")), "external export denial produces no file");
approved = true;
Check((await Run("export_artifact", new { artifact = modified.Id, path = Path.Combine(outside, "report.docx") })).Success && OfficeEngine.Hash(Path.Combine(outside, "report.docx")) == modified.Sha256, "approved export reads back exact SHA256");
Check(!(await Run("export_artifact", new { artifact = modified.Id, path = Path.Combine(outside, "report.docx") })).Success, "export refuses overwrite");
Check(!(await Run("read_office", new { path = Path.Combine(data, "work-tasks", taskId + ".json"), start = 0, count = 1 })).Success, "work metadata stays outside model file tools");
Check(!(await Run("create_office", new { name = "季度报告", file_name = "../bad.docx", content = Json(word) })).Success, "artifact path traversal refused");
Check(!(await Run("create_office", new { name = "季度报告", file_name = "CON.docx", content = Json(word) })).Success, "Windows reserved file names refused");
var before = work.Snapshot!.Artifacts.Length;
var bad = new { title = "错误", sheets = new[] { new { name = "数据", cells = new[] { new { address = "A1", formula = "1/0" } } } } };
Check(!(await Run("create_office", new { name = "业务数据", file_name = "bad.xlsx", content = Json(bad) })).Success && work.Snapshot.Artifacts.Length == before, "bad formula publishes no artifact");
Check(!Directory.EnumerateFiles(Path.Combine(work.WorkspaceRoot, "tasks", taskId), ".pending-*").Any(), "failed generation cleans temporary files");
using (var cancelled = new CancellationTokenSource())
{
    cancelled.Cancel();
    try { work.Produce("季度报告", "cancelled.docx", Json(word), null, cancelled.Token); Check(false, "cancelled production"); }
    catch (OperationCanceledException) { Check(work.Snapshot!.Artifacts.Length == before, "cancelled generation publishes no new artifact"); }
}
var expectedOperation = work.Snapshot!.Artifacts.Single(a => a.Id == artifacts[0].Id).OperationId!;
Check(work.IsObservation("create_office", expectedOperation, "{}", "inspect_artifact", Json(new { artifact = artifacts[0].Id })) &&
    !work.IsObservation("create_office", expectedOperation, "{}", "inspect_artifact", Json(new { artifact = artifacts[1].Id })), "resume matches exact uncertain creation operation");
runtime.BindWork(taskId, restoredGoal + "\n用户补充要求：请调整报告语言", true);
Reject(work.RequireCompletion, "actual user steering requires updated acceptance");
Check((await Run("work_define", new { definition = Json(definition) })).Success && work.Snapshot!.Artifacts.All(a => !a.Reviewed), "actual user supplement permits plan revision and invalidates old reviews");
Check(work.Snapshot!.Artifacts.Length == before, "plan revision retains all old file versions");
work.SetStatus("paused"); runtime.BindWork(taskId, work.Snapshot!.Goal, true);
Check(work.Snapshot!.Status == "running", "resume reactivates paused work without redefining goal");
var absentOperation = "run_absent";
Check(work.InspectOperation(expectedOperation).Contains("\"status\":\"published\"") &&
    work.InspectOperation(absentOperation).Contains("no_published_artifact"), "operation observation distinguishes published and absent deliverable");
Check(work.IsObservation("create_office", absentOperation, "{}", "inspect_operation", Json(new { operation_id = absentOperation })) &&
    !work.IsObservation("create_office", absentOperation, "{}", "inspect_operation", Json(new { operation_id = expectedOperation })), "absent operation observation matches exact interrupted identity");
approved = false;
try { await runtime.ExportFromWindowAsync(modified.Id, Path.Combine(outside, "denied-ui.docx"), default); Check(false, "UI export denial"); }
catch (InvalidOperationException) { Check(!File.Exists(Path.Combine(outside, "denied-ui.docx")), "UI export denial cannot report saved or write a file"); }
approved = true;
using (var sourcePdf = new UglyToad.PdfPig.Writer.PdfDocumentBuilder())
{
    var font = sourcePdf.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
    sourcePdf.AddPage(UglyToad.PdfPig.Content.PageSize.A4).AddText("Source revenue 3000", 12, new UglyToad.PdfPig.Core.PdfPoint(30, 700), font);
    sourcePdf.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
    var path = Path.Combine(runtime.Workspace, "source.pdf"); File.WriteAllBytes(path, sourcePdf.Build());
    var readPdf = await Run("read_pdf", new { path, start = 0, count = 1 });
    Check(readPdf.Success && readPdf.Output.Contains("Source revenue 3000") && readPdf.Output.Contains("\"total_pages\":2"), "PDF source reads actual paginated text layer");
    var scanned = await Run("read_pdf", new { path, start = 1, count = 1 });
    Check(scanned.Success && scanned.Output.Contains("\"requires_ocr\":true"), "image-only PDF pages do not invent text");
}
var noPlan = new WorkWorkspace(Path.Combine(root, "no-plan")); noPlan.Bind(Guid.NewGuid().ToString("N"), "生成Word报告");
Reject(noPlan.RequireCompletion, "Office request cannot claim completion before defining work");
var ordinary = new WorkWorkspace(Path.Combine(root, "ordinary")); ordinary.Bind(Guid.NewGuid().ToString("N"), "Word是什么"); ordinary.RequireCompletion();
Check(true, "ordinary Pro question requires no Office task");
runtime.BindWork(taskId, "light", false);
Check(!(await Run("create_office", new { name = "季度报告", file_name = "report.docx", content = Json(word) })).Success, "runtime enforces Pro capability independently of server");
Check(!Json(NativeToolCatalog.DefinitionsFor(true, true, true, true, true)).Contains("create_office") && Json(NativeToolCatalog.DefinitionsFor(true, true, true, true, true, true)).Contains("create_office"), "old/Light catalogs remain compatible");
File.AppendAllText(work.ArtifactPath(modified.Id), "tamper");
Reject(() => work.ArtifactPath(modified.Id), "changed bytes invalidate artifact identity");
Reject(work.RequireCompletion, "tampered artifact cannot complete");
var profiles = new ClearDesk.Desktop.PersonalizationPreferences(Path.Combine(root, "profile"));
Check(profiles.NameFor("jacky") == "jacky" && profiles.For("jacky").Color == "#F0F2F5", "personalization defaults to login and original mark color");
Check(new ClearDesk.Desktop.StartupGreetingPreferences().Greeting("小杰") == "欢迎，小杰。", "first welcome uses supplied nickname without changing account data");
profiles.Save("jacky", "小杰", "#3B82F6");
var profilesReloaded = new ClearDesk.Desktop.PersonalizationPreferences(Path.Combine(root, "profile"));
Check(profilesReloaded.NameFor("jacky") == "小杰" && profilesReloaded.NameFor("alice") == "alice" && profilesReloaded.For("alice").Color == "#F0F2F5", "nickname and theme persist per login without changing other accounts");
Reject(() => profiles.Save("jacky", "bad\nname", "#3B82F6"), "control characters cannot become displayed nickname");
Reject(() => profiles.Save("jacky", "小杰", "url(remote)"), "theme accepts only fixed local palette colors");
Check(profiles.NameFor("jacky") == "小杰", "invalid personalization does not publish partial preference");
profiles.Save("jacky", "jacky", "#F0F2F5");
Check(profiles.NameFor("jacky") == "jacky" && profiles.For("jacky").Nickname is null, "restore default follows login name and clears nickname override");
await WorkGatewayChecks.Run(root, Check);
File.WriteAllText(Path.Combine(root, "checks.json"), Json(new { passed = true, count = checks.Count, checks }));
Console.WriteLine("TOTAL " + checks.Count);

namespace ClearDesk.Desktop { public enum AgentVariant { Light, Pro } }
