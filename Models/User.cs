namespace SmartDesk.Api.Models;

public class User
{
  public const string StaffRole = "staff";
  public const string CustomerRole = "customer";

  public int Id {get; set;}
  public string Name {get; set;} = "";
  public required string Email {get;set;}
  public required string PasswordHash {get;set;}
  // "staff" sees and manages every ticket; "customer" only raises and sees their own.
  public string Role {get; set;}=StaffRole;
  // Demo accounts are only reachable through the "Try as customer / staff" buttons.
  // Password login is refused for them, so no demo password exists anywhere in the frontend.
  public bool IsDemo {get; set;}
};
