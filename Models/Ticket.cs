using System.ComponentModel.DataAnnotations;

namespace SmartDesk.Api.Models;

public class Ticket
{
    public int Id {get; set;}
    public required string Customer {get; set;}

    [EmailAddress]
    public required string Email {get; set;}
    public required string Subject {get; set;}

     // Staff move a ticket open -> processing -> completed.
     // Customers only see two states: "Processing" (open or processing) and "Completed".
     public const string StatusOpen = "open";
     public const string StatusProcessing = "processing";
     public const string StatusCompleted = "completed";
     public static readonly string[] ValidStatuses = [StatusOpen, StatusProcessing, StatusCompleted];
     public string Status {get; set;}=StatusOpen;

     public const string Unclassified = "UNCLASSIFIED";
     // Ordered lowest to highest — the index is the urgency's rank.
     public static readonly string[] ValidUrgencies = ["LOW", "MEDIUM", "HIGH"];

     // Final urgency. Stays UNCLASSIFIED if classification fails and the customer
     // chose nothing, so staff can see the ticket still needs a human to triage it.
     public string Urgency {get; set;}=Unclassified;

     // What the AI said, kept separately so staff can see when a customer raised it.
     public string? AiUrgency {get; set;}
     public bool UrgencyRaisedByCustomer {get; set;}

     // Filled in by the AI classifier. Null if classification failed.
     public string? Category {get; set;}
     public string? SuggestedReply {get; set;}

     // The customer account that raised the ticket.
     public int? CustomerUserId {get; set;}

     public DateTime CreatedAt {get; set;}= DateTime.UtcNow;

     public static int UrgencyRank(string? urgency) => Array.IndexOf(ValidUrgencies, urgency);
}
