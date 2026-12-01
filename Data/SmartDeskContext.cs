// DbContext is the bridge between C# and PostgreSQL.
// It tells Entity Framework: here are my models,
// here is the database connection, create the tables for me.
// ============================================================

using Microsoft.EntityFrameworkCore;
using SmartDesk.Api.Models;

namespace SmartDesk.Api.Data;

// DbContext is the Entity Framework base class.
// It provides all the database operations:
// SaveChanges(), Find(), Add(), Remove() etc.

public class SmartDeskContext: DbContext
{
    // ASP.NET passes database options (connection string, provider)
    // through dependency injection. This constructor receives them.
    public SmartDeskContext(DbContextOptions<SmartDeskContext>options)
        : base(options)
        {

        }
        // DbSet = a table in the database.
        // DbSet<Ticket> = the tickets table.

        public DbSet<Ticket> Tickets {get;set;}
        public DbSet<User> Users {get;set;}
        public DbSet<DemoSession> DemoSessions {get;set;}

        //OnModelCreating => Customise how Entity Framework maps models to tables.
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // No seeded tickets: every complaint belongs to a real or demo customer who wrote it.

            // Each "Try" browser gets one DemoSession row; Key is looked up on every click.
            modelBuilder.Entity<DemoSession>().HasIndex(d => d.Key).IsUnique();

        // The shared demo staff account for the "Try as staff" button (POST /api/auth/demo).
        // Demo customers are created one per visitor by AuthController.Demo, not seeded.
        // Demo accounts have no password: "!" is not a valid bcrypt hash, and AuthController.Login
        // refuses IsDemo accounts before checking one. The only way in is the demo button.
        modelBuilder.Entity <User>().HasData(
            new User
            {
                Id = 1,
                Email = "staff@smartdesk.com",
                PasswordHash = DemoNoPassword,
                Name = "Demo Staff",
                Role = User.StaffRole,
                IsDemo = true
            }
         );
        }

        public const string DemoNoPassword = "!";
}
