namespace SmartDesk.Api.Models;

// One row per browser that used a "Try as customer" or "Try as staff" button.
// Key is a random id the browser keeps, so the same visitor returns to the same
// demo account (and sees their own complaints) instead of getting a new one each click.
public class DemoSession
{
    public int Id { get; set; }
    public required string Key { get; set; }
    public required string Role { get; set; }

    // The demo user this session signs in as. Each customer session has its own
    // demo customer; all staff sessions share the one demo staff account.
    public int UserId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastUsedAt { get; set; } = DateTime.UtcNow;
    // How many times this browser clicked the button.
    public int Visits { get; set; } = 1;
}
