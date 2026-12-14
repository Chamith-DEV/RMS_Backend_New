using Microsoft.EntityFrameworkCore;
using RMS.Application.DTOs;
using RMS.Application.Interfaces;
using RMS.Domain.DEntities;
using RMS.Infrastructure.Data;


namespace RMS.Application.Services;

public class KitchenService : IKitchenService
{
    private readonly RMSDbContext _db;

    public KitchenService(RMSDbContext db)
    {
        _db = db;
    }

    public async Task<(List<KitchenTicketDto> tickets, string? error)> GetTicketsByStationAsync(string station)
    {
        if (!StationParser.TryParse(station, out var stationEnum))
            return (new(), StationParser.InvalidMessage);

        var tickets = await _db.KitchenTickets
            .Include(kt => kt.Order)
                .ThenInclude(o => (o as DineInOrder)!.Table)
            .Include(kt => kt.AcceptedByStaff)
            .Include(kt => kt.Items)
                .ThenInclude(kti => kti.OrderItem)
                    .ThenInclude(oi => oi.MenuItem)
            .Include(kt => kt.Items)
                .ThenInclude(kti => kti.OrderItem)
                    .ThenInclude(oi => oi.Modifiers)
                        .ThenInclude(m => m.Modifier)
            .Where(kt => kt.Station == stationEnum)
            .OrderByDescending(kt => kt.SentAt)
            .ToListAsync();

        return (tickets.Select(OrderService.MapTicketToDto).ToList(), null);
    }

    public async Task<(List<KitchenTicketDto> tickets, string? error)> GetActiveTicketsByStationAsync(string station)
    {
        if (!StationParser.TryParse(station, out var stationEnum))
            return (new(), StationParser.InvalidMessage);

        var tickets = await _db.KitchenTickets
            .Include(kt => kt.Order)
                .ThenInclude(o => (o as DineInOrder)!.Table)
            .Include(kt => kt.AcceptedByStaff)
            .Include(kt => kt.Items)
                .ThenInclude(kti => kti.OrderItem)
                    .ThenInclude(oi => oi.MenuItem)
            .Include(kt => kt.Items)
                .ThenInclude(kti => kti.OrderItem)
                    .ThenInclude(oi => oi.Modifiers)
                        .ThenInclude(m => m.Modifier)
            .Where(kt => kt.Station == stationEnum
                      && (kt.Status == KotStatus.New || kt.Status == KotStatus.Accepted))
            .OrderBy(kt => kt.SentAt)
            .ToListAsync();

        return (tickets.Select(OrderService.MapTicketToDto).ToList(), null);
    }

    public async Task<DateTime?> GetSentAtAsync(int kotId) =>
        await _db.KitchenTickets
            .Where(kt => kt.KOTID == kotId)
            .Select(kt => (DateTime?)kt.SentAt)
            .FirstOrDefaultAsync();

    public async Task<(KitchenTicketDto? ticket, string? error)> AcceptTicketAsync(
        int kotId, int staffID)
    {
        var ticket = await _db.KitchenTickets.FindAsync(kotId);
        if (ticket == null)
            return (null, "Ticket not found.");

        if (ticket.Status != KotStatus.New)
            return (null, $"Ticket is already '{ticket.Status}'.");

        ticket.Status = KotStatus.Accepted;
        ticket.AcceptedByStaffID = staffID;
        ticket.AcceptedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        var loaded = await LoadFullTicketAsync(kotId);
        return (loaded, null);
    }

    public async Task<(KitchenTicketDto? ticket, string? error)> MarkReadyAsync(
        int kotId, int staffID)
    {
        var ticket = await _db.KitchenTickets.FindAsync(kotId);
        if (ticket == null)
            return (null, "Ticket not found.");

        if (ticket.Status == KotStatus.Ready)
            return (null, "Ticket is already marked Ready.");

        if (ticket.Status == KotStatus.Cancelled)
            return (null, "Ticket was cancelled.");

        if (ticket.Status == KotStatus.New)
            return (null, "Ticket must be Accepted before it can be marked Ready.");

        // A ticket created in PrintOnly mode never went through the KDS workflow.
        if (ticket.Status == KotStatus.Printed)
            return (null, "Ticket was printed and cannot be marked Ready.");

        ticket.Status = KotStatus.Ready;
        ticket.ReadyAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        var loaded = await LoadFullTicketAsync(kotId);
        return (loaded, null);
    }

    public Task<KitchenTicketDto?> GetTicketAsync(int kotId) => LoadFullTicketAsync(kotId);

    private async Task<KitchenTicketDto?> LoadFullTicketAsync(int kotId)
    {
        var ticket = await _db.KitchenTickets
            .Include(kt => kt.Order)
                .ThenInclude(o => (o as DineInOrder)!.Table)
            .Include(kt => kt.AcceptedByStaff)
            .Include(kt => kt.Items)
                .ThenInclude(kti => kti.OrderItem)
                    .ThenInclude(oi => oi.MenuItem)
            .Include(kt => kt.Items)
                .ThenInclude(kti => kti.OrderItem)
                    .ThenInclude(oi => oi.Modifiers)
                        .ThenInclude(m => m.Modifier)
            .FirstOrDefaultAsync(kt => kt.KOTID == kotId);

        return ticket == null ? null : OrderService.MapTicketToDto(ticket);
    }
}