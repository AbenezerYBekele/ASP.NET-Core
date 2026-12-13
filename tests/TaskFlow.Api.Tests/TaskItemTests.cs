using TaskFlow.Api.Domain;

namespace TaskFlow.Api.Tests;

public sealed class TaskItemTests
{
    private static readonly DateTime Now = new(2026, 3, 10, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now);

    [Fact]
    public void Setting_the_same_status_again_keeps_the_original_completion_time()
    {
        var task = new TaskItem { Title = "t" };
        task.SetStatus(TaskItemStatus.Done, Now);

        task.SetStatus(TaskItemStatus.Done, Now.AddHours(1));

        Assert.Equal(Now, task.CompletedAt);
    }

    [Theory]
    [InlineData(-1, TaskItemStatus.Todo, true)]
    [InlineData(-1, TaskItemStatus.InProgress, true)]
    [InlineData(-1, TaskItemStatus.Done, false)]
    [InlineData(0, TaskItemStatus.Todo, false)]
    [InlineData(1, TaskItemStatus.Todo, false)]
    public void Overdue_only_when_the_due_date_has_passed_and_the_task_is_not_done(int dueInDays, TaskItemStatus status, bool expected)
    {
        var task = new TaskItem { Title = "t", DueDate = Today.AddDays(dueInDays) };
        task.SetStatus(status, Now);

        Assert.Equal(expected, task.IsOverdue(Today));
    }

    [Fact]
    public void A_task_without_a_due_date_is_never_overdue()
    {
        Assert.False(new TaskItem { Title = "t" }.IsOverdue(Today));
    }
}
