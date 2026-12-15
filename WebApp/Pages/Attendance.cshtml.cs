using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Data;
using StudentPerformance.Web.Services;

namespace StudentPerformance.Web.Pages;

public sealed class AttendanceModel : PageModel
{
    private readonly WorkspaceDb _db;
    private readonly WorkspaceAuditService _audit;

    public AttendanceModel(WorkspaceDb db, WorkspaceAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public JournalDetailHeader? Journal { get; private set; }
    public List<AttendanceSessionRow> Sessions { get; private set; } = new();
    public List<JournalStudentRow> Students { get; private set; } = new();
    public AttendanceSessionRow? SelectedSession { get; private set; }
    public List<AttendanceStudentRow> SelectedAttendance { get; private set; } = new();
    public string? LoadError { get; private set; }

    [BindProperty]
    public AttendanceSessionInput SessionInput { get; set; } = new();

    [BindProperty]
    public int SelectedSessionId { get; set; }

    [BindProperty]
    public List<AttendanceRecordInput> Records { get; set; } = new();

    public IActionResult OnGet(int id, int? sessionId = null)
    {
        return LoadPage(id, sessionId);
    }

    public IActionResult OnPostCreateSession(int id)
    {
        try
        {
            int sessionId = _db.CreateAttendanceSession(
                id,
                SessionInput.SessionDate,
                SessionInput.SessionType,
                SessionInput.Topic);

            _audit.Record("attendance.session_created", "journal_session", sessionId.ToString(), "Создано занятие в журнале.");
            TempData["AttendanceNotice"] = "Занятие создано. Теперь отметьте посещаемость студентов.";
            return RedirectToPage(new { id, sessionId });
        }
        catch (Exception ex)
        {
            TempData["AttendanceError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
            return RedirectToPage(new { id });
        }
    }

    public IActionResult OnPostSaveAttendance(int id)
    {
        try
        {
            var updates = Records.Select(x => new AttendanceRecordUpdate
            {
                StudentId = x.StudentId,
                Status = x.Status
            }).ToList();

            _db.SaveAttendance(id, SelectedSessionId, updates);
            _audit.Record("attendance.records_saved", "journal_session", SelectedSessionId.ToString(), "Сохранены отметки посещаемости студентов.");
            TempData["AttendanceNotice"] = "Посещаемость сохранена.";
        }
        catch (Exception ex)
        {
            TempData["AttendanceError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
        }

        return RedirectToPage(new { id, sessionId = SelectedSessionId });
    }

    private IActionResult LoadPage(int id, int? sessionId)
    {
        try
        {
            Journal = _db.GetJournal(id);
            if (Journal is null) return NotFound();

            Students = _db.GetJournalStudents(id);
            Sessions = _db.GetJournalAttendanceSessions(id);

            SelectedSessionId = sessionId.HasValue && Sessions.Any(x => x.Id == sessionId.Value)
                ? sessionId.Value
                : Sessions.FirstOrDefault()?.Id ?? 0;

            SelectedSession = Sessions.FirstOrDefault(x => x.Id == SelectedSessionId);
            if (SelectedSession is not null)
                SelectedAttendance = _db.GetAttendanceForSession(id, SelectedSession.Id);
        }
        catch (Exception ex)
        {
            LoadError = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
        }

        return Page();
    }
}

public sealed class AttendanceSessionInput
{
    public DateTime SessionDate { get; set; } = DateTime.Today;
    public string SessionType { get; set; } = "Практическое занятие";
    public string Topic { get; set; } = "";
}

public sealed class AttendanceRecordInput
{
    public string StudentId { get; set; } = "";
    public string Status { get; set; } = "";
}
