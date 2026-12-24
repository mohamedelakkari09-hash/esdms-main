using ECDMS.Domain.Enums;
using ECDMS.Domain.Rules;
using FluentAssertions;
using Xunit;

namespace ECDMS.UnitTests.Domain;

/// <summary>مصفوفة دورة حياة الحادث (R-01 وما يتبعها — docs/phase-0/04-workflows.md).</summary>
public sealed class IncidentStatusTransitionsTests
{
    [Fact]
    public void Every_status_has_at_least_one_outgoing_transition()
    {
        foreach (var status in Enum.GetValues<IncidentStatus>())
        {
            IncidentStatusTransitions.AllowedTransitions(status)
                .Should().NotBeEmpty($"الحالة {status} يجب ألّا تكون نهاية ميتة في دورة الحياة");
        }
    }

    [Theory]
    [InlineData(IncidentStatus.New, IncidentStatus.UnderReview)]
    [InlineData(IncidentStatus.UnderReview, IncidentStatus.Verifying)]
    [InlineData(IncidentStatus.Verifying, IncidentStatus.Confirmed)]
    [InlineData(IncidentStatus.Responding, IncidentStatus.UnderControl)]
    [InlineData(IncidentStatus.UnderControl, IncidentStatus.Recovering)]
    [InlineData(IncidentStatus.Closed, IncidentStatus.Reopened)]
    public void Forward_transitions_are_allowed(IncidentStatus from, IncidentStatus to)
        => IncidentStatusTransitions.CanTransition(from, to).Should().BeTrue();

    [Theory]
    [InlineData(IncidentStatus.New, IncidentStatus.Confirmed)]
    [InlineData(IncidentStatus.New, IncidentStatus.Closed)]
    [InlineData(IncidentStatus.Closed, IncidentStatus.Responding)]
    [InlineData(IncidentStatus.New, IncidentStatus.New)]
    public void Skipping_or_repeating_states_is_forbidden(IncidentStatus from, IncidentStatus to)
        => IncidentStatusTransitions.CanTransition(from, to).Should().BeFalse();

    [Fact]
    public void No_state_transitions_to_itself()
    {
        foreach (var status in Enum.GetValues<IncidentStatus>())
        {
            IncidentStatusTransitions.AllowedTransitions(status).Should().NotContain(status);
        }
    }

    [Theory]
    [InlineData(IncidentStatus.AwaitingFinalReview, IncidentStatus.Closed)]
    [InlineData(IncidentStatus.Closed, IncidentStatus.Reopened)]
    public void Closing_and_reopening_require_a_reason(IncidentStatus from, IncidentStatus to)
        => IncidentStatusTransitions.RequiresReason(from, to).Should().BeTrue();

    [Fact]
    public void Routine_forward_step_does_not_require_a_reason()
        => IncidentStatusTransitions.RequiresReason(IncidentStatus.Verifying, IncidentStatus.Confirmed)
            .Should().BeFalse();

    [Fact]
    public void Close_outside_final_review_is_the_exceptional_path()
    {
        // R-06: الإغلاق من المراجعة النهائية هو المسار الاعتيادي.
        IncidentStatusTransitions.IsExceptionalClose(IncidentStatus.AwaitingFinalReview, IncidentStatus.Closed)
            .Should().BeFalse();

        // أي إغلاق من حالة أخرى = استثناء يلزم سبباً وصلاحية override.
        IncidentStatusTransitions.IsExceptionalClose(IncidentStatus.UnderControl, IncidentStatus.Closed)
            .Should().BeTrue();
    }
}
