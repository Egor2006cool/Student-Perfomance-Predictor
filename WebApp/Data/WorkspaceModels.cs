namespace StudentPerformance.Web.Data;

public sealed class DashboardSummary
{
    public DatabaseStatus Database { get; set; } = new();
    public int Groups { get; set; }
    public int Students { get; set; }
    public int Disciplines { get; set; }
    public int Journals { get; set; }
    public int StudyPeriods { get; set; }
    public int Categories { get; set; }
    public int TaskTemplates { get; set; }
}

public sealed class DatabaseStatus
{
    public bool Exists { get; set; }
    public bool Ready { get; set; }
    public string Message { get; set; } = "";
    public string DisplayPath { get; set; } = "";
}

public sealed class GroupRow
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int StudentCount { get; set; }
}

public sealed class MembershipRow
{
    public string StudentId { get; set; } = "";
    public int GroupId { get; set; }
    public string FullName { get; set; } = "";
    public string PeriodName { get; set; } = "";
    public string CreatedAt { get; set; } = "";
}

public sealed class YearRow
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string StartDate { get; set; } = "";
    public string EndDate { get; set; } = "";
}

public sealed class PeriodRow
{
    public int Id { get; set; }
    public int AcademicYearId { get; set; }
    public string YearName { get; set; } = "";
    public string Name { get; set; } = "";
    public string StartDate { get; set; } = "";
    public string EndDate { get; set; } = "";
    public bool IsClosed { get; set; }
}

public sealed class LookupRow
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

public sealed class DisciplineRow
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
}

public sealed class CategoryRow
{
    public int Id { get; set; }
    public int DisciplineId { get; set; }
    public string Name { get; set; } = "";
}

public sealed class TaskTemplateRow
{
    public int Id { get; set; }
    public int DisciplineId { get; set; }
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public int Importance { get; set; }
}

public sealed class JournalRow
{
    public int Id { get; set; }
    public string DisciplineName { get; set; } = "";
    public string GroupCode { get; set; } = "";
    public string PeriodName { get; set; } = "";
    public int StudentCount { get; set; }
    public string SettingsMode { get; set; } = "";
}
