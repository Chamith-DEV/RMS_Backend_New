using RMS.Application.DTOs;
using RMS.Application.Services;
using RMS.Tests.Support;

namespace RMS.Tests.Kitchen;

// One auto-print per ticket across tabs and print PCs.
public class PrintClaimServiceTests
{
    private readonly FakeTime _time = new(new DateTime(2026, 12, 10, 9, 0, 0));
    private readonly PrintClaimService _claims;

    // Sent after the service started, like every ticket in normal running.
    private static readonly DateTime Sent = new(2026, 12, 10, 9, 0, 5, DateTimeKind.Utc);

    public PrintClaimServiceTests() => _claims = new PrintClaimService(_time);

    private (string? token, ErrorDto? error) Auto(int id = 1, PrintClaimKind kind = PrintClaimKind.Kot) =>
        _claims.Claim(id, kind, Sent, manual: false);

    private (string? token, ErrorDto? error) Manual(int id = 1) =>
        _claims.Claim(id, PrintClaimKind.Kot, Sent, manual: true);

    [Fact]
    public void Of_many_simultaneous_claims_exactly_one_wins()
    {
        var results = new (string? token, ErrorDto? error)[200];

        Parallel.For(0, results.Length, i => results[i] = Auto());

        Assert.Single(results, r => r.token != null);
        Assert.All(results.Where(r => r.token == null), r => Assert.Equal("PRINT_IN_PROGRESS", r.error?.Code));
    }

    [Fact]
    public void A_printed_ticket_cannot_be_claimed_again_even_by_hand()
    {
        var token = Auto().token!;
        Assert.True(_claims.Complete(1, PrintClaimKind.Kot, token));
        _time.Advance(TimeSpan.FromMinutes(5));

        Assert.Equal("PRINT_ALREADY_DONE", Auto().error?.Code);
        Assert.Equal("PRINT_ALREADY_DONE", Manual().error?.Code);
    }

    [Fact]
    public void An_unfinished_claim_is_never_auto_printed_again_but_a_person_can_take_it_over()
    {
        var first = Auto().token!;

        Assert.Equal("PRINT_IN_PROGRESS", Manual().error?.Code);   // still fresh
        _time.Advance(PrintClaimService.UnconfirmedAfter);

        Assert.Equal("Unconfirmed", Assert.Single(_claims.GetAll()).State);
        Assert.Equal("PRINT_IN_PROGRESS", Auto().error?.Code);
        Assert.NotNull(Manual().token);
        Assert.Equal("PRINT_IN_PROGRESS", Manual().error?.Code);   // a second person at the same moment
        Assert.False(_claims.Complete(1, PrintClaimKind.Kot, first));
    }

    [Fact]
    public void A_failed_print_is_released_by_its_owner_only()
    {
        var token = Auto().token!;

        Assert.False(_claims.Release(1, PrintClaimKind.Kot, "someone-else"));
        Assert.True(_claims.Release(1, PrintClaimKind.Kot, token));
        Assert.NotNull(Auto().token);
    }

    [Fact]
    public void The_ticket_and_its_cancellation_slip_are_claimed_separately()
    {
        Assert.NotNull(Auto(1, PrintClaimKind.Kot).token);
        Assert.NotNull(Auto(1, PrintClaimKind.Cancel).token);
        Assert.NotNull(Auto(2, PrintClaimKind.Kot).token);
    }

    [Fact]
    public void A_ticket_sent_before_the_api_started_is_only_printed_by_hand()
    {
        _time.Advance(TimeSpan.FromMinutes(3));
        var restarted = new PrintClaimService(_time);

        Assert.Equal("PRINT_NEEDS_CONFIRMATION",
            restarted.Claim(1, PrintClaimKind.Kot, Sent, manual: false).error?.Code);
        Assert.Empty(restarted.GetAll());
        Assert.NotNull(restarted.Claim(1, PrintClaimKind.Kot, Sent, manual: true).token);

        // A cancellation slip for that ticket still prints by itself.
        Assert.NotNull(restarted.Claim(1, PrintClaimKind.Cancel, Sent, manual: false).token);
    }

    [Fact]
    public void Old_claims_are_dropped()
    {
        Auto();
        _time.Advance(PrintClaimService.KeepFor + TimeSpan.FromSeconds(1));

        Assert.Empty(_claims.GetAll());
    }
}
