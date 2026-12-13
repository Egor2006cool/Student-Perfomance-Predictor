using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Data;

namespace StudentPerformance.Web.Pages;

public sealed class GroupsModel : PageModel
{
    private readonly WorkspaceDb _db;

    public GroupsModel(WorkspaceDb db) => _db = db;

    public DashboardSummary Summary { get; private set; } = new();
    public List<GroupRow> Groups { get; private set; } = new();
    public List<MembershipRow> Memberships { get; private set; } = new();
    public List<LookupRow> Periods { get; private set; } = new();
    public int SelectedGroupId { get; private set; }

    [BindProperty] public string NewGroupCode { get; set; } = "";
    [BindProperty] public string NewGroupName { get; set; } = "";
    [BindProperty] public string StudentFullName { get; set; } = "";
    [BindProperty] public int GroupId { get; set; }
    [BindProperty] public int StudyPeriodId { get; set; }
    [BindProperty] public bool ReuseExisting { get; set; }

    public void OnGet(int? groupId) => LoadData(groupId ?? 0);

    public IActionResult OnPostCreateGroup()
    {
        if (string.IsNullOrWhiteSpace(NewGroupCode))
            ModelState.AddModelError(nameof(NewGroupCode), "Укажите код или номер группы.");
        if (!ModelState.IsValid)
        {
            LoadData();
            return Page();
        }

        try
        {
            _db.CreateGroup(NewGroupCode, NewGroupName);
            var createdGroupId = _db.GetGroups().OrderByDescending(x => x.Id).FirstOrDefault()?.Id;
            TempData["Success"] = "Группа создана.";
            return RedirectToPage(new { groupId = createdGroupId });
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, "Не удалось создать группу: " + ex.Message);
            LoadData();
            return Page();
        }
    }

    public IActionResult OnPostAddStudent()
    {
        if (string.IsNullOrWhiteSpace(StudentFullName))
            ModelState.AddModelError(nameof(StudentFullName), "Укажите ФИО студента.");
        if (GroupId <= 0 || StudyPeriodId <= 0)
            ModelState.AddModelError(string.Empty, "Выберите группу и учебный период.");
        if (!ModelState.IsValid)
        {
            LoadData(GroupId);
            return Page();
        }

        try
        {
            _db.AddStudentToGroup(StudentFullName, GroupId, StudyPeriodId, ReuseExisting);
            TempData["Success"] = "Студент добавлен в группу на выбранный учебный период.";
            return RedirectToPage(new { groupId = GroupId });
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, "Не удалось добавить студента: " + ex.Message);
            LoadData(GroupId);
            return Page();
        }
    }

    private void LoadData(int groupId = 0)
    {
        Summary = _db.GetDashboard();
        if (!Summary.Database.Ready) return;

        Groups = _db.GetGroups();
        Periods = _db.GetActivePeriods();
        SelectedGroupId = Groups.Any(g => g.Id == groupId)
            ? groupId
            : Groups.FirstOrDefault()?.Id ?? 0;
        GroupId = SelectedGroupId;
        if (SelectedGroupId > 0) Memberships = _db.GetMemberships(SelectedGroupId);
    }
}
