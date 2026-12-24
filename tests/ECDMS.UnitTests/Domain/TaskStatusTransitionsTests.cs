using TaskStatus = ECDMS.Domain.Enums.TaskStatus;
using ECDMS.Domain.Rules;
using FluentAssertions;
using Xunit;

namespace ECDMS.UnitTests.Domain;

/// <summary>مصفوفة انتقالات المهمة — تدفق المهمة في docs/phase-0/04-workflows.md.</summary>
public sealed class TaskStatusTransitionsTests
{
    [Fact]
    public void Every_status_has_at_least_one_outgoing_transition()
    {
        foreach (var status in Enum.GetValues<TaskStatus>())
        {
            TaskStatusTransitions.AllowedTransitions(status)
                .Should().NotBeEmpty($"الحالة {status} يجب ألّا تكون نهاية ميتة");
        }
    }

    [Theory]
    [InlineData(TaskStatus.New, TaskStatus.Assigned)]
    [InlineData(TaskStatus.Assigned, TaskStatus.InProgress)]
    [InlineData(TaskStatus.InProgress, TaskStatus.Completed)]
    [InlineData(TaskStatus.Completed, TaskStatus.InProgress)]
    [InlineData(TaskStatus.Cancelled, TaskStatus.New)]
    public void Forward_and_recovery_transitions_are_allowed(TaskStatus from, TaskStatus to)
        => TaskStatusTransitions.CanTransition(from, to).Should().BeTrue();

    [Theory]
    [InlineData(TaskStatus.New, TaskStatus.Completed)]
    [InlineData(TaskStatus.Assigned, TaskStatus.Completed)]
    [InlineData(TaskStatus.Completed, TaskStatus.Cancelled)]
    [InlineData(TaskStatus.New, TaskStatus.New)]
    public void Skipping_or_repeating_task_states_is_forbidden(TaskStatus from, TaskStatus to)
        => TaskStatusTransitions.CanTransition(from, to).Should().BeFalse();

    [Fact]
    public void No_state_transitions_to_itself()
    {
        foreach (var status in Enum.GetValues<TaskStatus>())
        {
            TaskStatusTransitions.AllowedTransitions(status).Should().NotContain(status);
        }
    }

    [Fact]
    public void Cancellation_can_be_restored()
        => TaskStatusTransitions.AllowedTransitions(TaskStatus.Cancelled)
            .Should().Equal(TaskStatus.New);

    [Fact]
    public void Completing_a_task_requires_a_completion_report()
    {
        TaskStatusTransitions.RequiresCompletionReport(TaskStatus.Completed).Should().BeTrue();
        TaskStatusTransitions.RequiresCompletionReport(TaskStatus.InProgress).Should().BeFalse();
        TaskStatusTransitions.RequiresCompletionReport(TaskStatus.Assigned).Should().BeFalse();
    }
}
