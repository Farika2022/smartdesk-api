using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using SmartDesk.Api.Models;
using Microsoft.EntityFrameworkCore;
using SmartDesk.Api.Data;
using Microsoft.AspNetCore.Authorization;
using SmartDesk.Api.Services;
using Microsoft.AspNetCore.RateLimiting;

namespace SmartDesk.Api.Controllers;

//[ApiController]=> Tells .NET: this is an API controller.
// Enables automatic request validation, model binding,
// and proper error responses. Always add this to API controllers.

[Authorize]
[ApiController]

//[Route("api/[controller]")]=> Sets the URL prefix for all endpoints in this controller.
// [controller] = the class name minus "Controller".
// TicketsController → /api/tickets
[Route("api/[controller]")]
public class TicketsController : ControllerBase
{

     // _context is the database connection.
    // readonly = it is set once in the constructor and never changed.
    private readonly SmartDeskContext _context;
    private readonly ITicketClassifierService _classifier;
    private readonly ILogger<TicketsController> _logger;

   // .NET automatically passes SmartDeskContext here.
   // This is dependency injection — never create _context manually.
   // .NET creates it, manages the connection, and disposes it after the request.
   public TicketsController(SmartDeskContext context, ITicketClassifierService classifier, ILogger<TicketsController> logger)
   {
    _context = context;
    _classifier = classifier;
    _logger = logger;
   }

    // The logged-in user's id, read from the JWT (set by AuthController.GenerateToken).
    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private bool IsStaff => User.IsInRole(Models.User.StaffRole);

    // Staff see every ticket; a customer only sees the tickets they raised.
    private IQueryable<Ticket> VisibleTickets()
    {
        if (IsStaff) return _context.Tickets;
        var userId = CurrentUserId;
        return _context.Tickets.Where(t => t.CustomerUserId == userId);
    }

    // GET /api/tickets
    // Returns the tickets this user is allowed to see, as a JSON array.
[HttpGet]
public async Task< IActionResult >GetAll()
{
    var tickets = await VisibleTickets().ToListAsync();
    // Ok() returns HTTP 200 with the data as JSON.
    return Ok(tickets);
}

 // This is a route parameter. /api/tickets/10001 sets id = 10001.
// .NET automatically extracts it and passes it to the method.
[HttpGet("{id}")]
public async Task<IActionResult> GetById (int id)
{
    // A customer asking for someone else's ticket gets 404 —
    // we don't even confirm that the ticket exists.
    var ticket = await VisibleTickets().FirstOrDefaultAsync(t => t.Id == id);

    if (ticket==null) return NotFound();
    return Ok(ticket);
}

    // POST /api/tickets/suggest
    // Live hint while the customer types: urgency, category and tips. Nothing is saved.
    // 204 No Content = the AI is unavailable right now; the form just shows no hint.
    [Authorize(Roles = Models.User.CustomerRole)]
    [EnableRateLimiting(RateLimits.Ai)]
    [HttpPost("suggest")]
    public async Task<IActionResult> Suggest([FromBody] SuggestRequest request)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(HttpContext.RequestAborted);
        cts.CancelAfter(TimeSpan.FromSeconds(5));

        TicketSuggestion? suggestion = null;
        try
        {
            suggestion = await _classifier.SuggestAsync(request.Text.Trim(), cts.Token);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "AI suggestion failed");
        }

        if (suggestion == null || !Ticket.ValidUrgencies.Contains(suggestion.Urgency)) return NoContent();
        return Ok(new { urgency = suggestion.Urgency, category = suggestion.Category, tips = suggestion.Tips.Take(3) });
    }

    //  [HttpPost] => Handles POST requests — creating a new ticket.
    // Only customers raise tickets; staff work on them.
    // Rate limited because each submit calls the AI once.
    [Authorize(Roles = Models.User.CustomerRole)]
    [EnableRateLimiting(RateLimits.Ai)]
    [HttpPost]
    public async Task< IActionResult> Create ([FromBody]CreateTicketRequest request)
    {
        // .NET automatically validates the incoming data.
         // This is the server-side validation layer.
         // React validates first (client-side). .NET validates again (server-side).
         if (!ModelState.IsValid) return BadRequest (ModelState);

         var requested = request.RequestedUrgency?.ToUpperInvariant();
         if (requested != null && !Ticket.ValidUrgencies.Contains(requested))
         {
             return BadRequest(new { message = "RequestedUrgency must be LOW, MEDIUM or HIGH" });
         }

         // The server owns every other field — the client only sends what the customer typed.
         var ticket = new Ticket
         {
             Customer = request.Customer.Trim(),
             Email = request.Email.Trim(),
             Subject = request.Subject.Trim(),
             Status = Ticket.StatusOpen,
             Urgency = Ticket.Unclassified,
             CustomerUserId = CurrentUserId,
             CreatedAt = DateTime.UtcNow,
         };

         // Best-effort AI classification. Any failure (missing/invalid key, network
         // error, timeout, bad response) is caught here and the ticket is still created.
         try
         {
             using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
             var classification = await _classifier.ClassifyAsync(ticket.Customer, ticket.Subject, cts.Token);
             if (classification != null && Ticket.ValidUrgencies.Contains(classification.Urgency))
             {
                 ticket.AiUrgency = classification.Urgency;
                 ticket.Category = classification.Category;
                 ticket.SuggestedReply = classification.SuggestedReply;
             }
         }
         catch (Exception ex)
         {
             _logger.LogWarning(ex, "AI classification failed for a new ticket; using the customer's choice or UNCLASSIFIED");
         }

         // A customer may raise the urgency but never lower it below the AI's,
         // so the final urgency is the higher of the two. Enforced here, not just in the UI.
         // If the AI failed and the customer chose nothing, it stays UNCLASSIFIED for staff to triage.
         var candidates = new[] { ticket.AiUrgency, requested }.Where(u => u != null).ToList();
         if (candidates.Count > 0)
         {
             ticket.Urgency = candidates.MaxBy(Ticket.UrgencyRank)!;
         }
         // Only "raised" when there was an AI urgency to raise from.
         ticket.UrgencyRaisedByCustomer = requested != null && ticket.AiUrgency != null
             && Ticket.UrgencyRank(requested) > Ticket.UrgencyRank(ticket.AiUrgency);

         _context.Tickets.Add(ticket);

        // THIS is when data is actually written to PostgreSQL.
        await _context.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = ticket.Id }, ticket);

   }

     // PATCH /api/tickets/{id}
     // Staff move a ticket through open -> processing -> completed.
     [Authorize(Roles = Models.User.StaffRole)]
     [HttpPatch("{id}")]
     public async Task<IActionResult> UpdateStatus (int id, [FromBody]UpdateStatusRequest request)
     {
        var status = request.Status.ToLowerInvariant();
        if (!Ticket.ValidStatuses.Contains(status))
        {
            return BadRequest(new { message = $"Status must be one of: {string.Join(", ", Ticket.ValidStatuses)}" });
        }

        var ticket= await _context.Tickets.FindAsync(id);
        if (ticket==null) return NotFound();

        ticket.Status=status;
        await _context.SaveChangesAsync();
        return Ok(ticket);
     }

}

// What a customer sends when submitting a complaint. Everything else is set by the server.
public class CreateTicketRequest
{
    [Required, StringLength(100, MinimumLength = 1)]
    public required string Customer {get;set;}

    [Required, EmailAddress]
    public required string Email {get;set;}

    [Required, StringLength(500, MinimumLength = 1)]
    public required string Subject {get;set;}

    // Optional. Only counts if it is higher than the AI's urgency.
    public string? RequestedUrgency {get;set;}
}

public class SuggestRequest
{
    [Required, StringLength(500, MinimumLength = 15)]
    public required string Text {get;set;}
}

// PATCH only accepts { status: "processing" } — not a full Ticket.
// This class defines exactly what the PATCH endpoint accepts.
// Sending extra fields = ignored. Missing status = validation error.

public class UpdateStatusRequest
{
    public required string Status {get;set;}
}
