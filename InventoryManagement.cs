// ============================================================================
// InventoryManager — Code Review Exercise
//
// This is a small ASP.NET Core Web API for reserving and selling inventory.
// A client first books an item, reserving stock against a client-supplied
// reservationId, and later calls complete to finalize the sale. Clients may
// retry either call (timeouts, redelivery, etc.) and stock must never be oversold.
//
// Please review the code below and note any issues you find — anything that
// looks off. No need to run it; a read-through review is fine.
// ============================================================================

using Microsoft.AspNetCore.Mvc;
using InventoryManager.Models;
using InventoryManager.Services;

// ---------------------------------------------------------------------------
// Program.cs — application startup
// ---------------------------------------------------------------------------

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddSingleton<IInventoryService, InventoryService>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthorization();
app.MapControllers();

app.Run();

// ---------------------------------------------------------------------------
// Models/InventoryItem.cs + Models/Reservation.cs
// ---------------------------------------------------------------------------

namespace InventoryManager.Models
{
    public class InventoryItem
    {
        public string Sku { get; set; } = string.Empty;
        public int AvailableQuantity { get; set; }
        public int ReservedQuantity { get; set; }
    }

    public enum ReservationStatus
    {
        Booked,
        Completed
    }

    public class Reservation
    {
        public string Id { get; set; } = string.Empty;
        public string Sku { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public DateTime BookedAt { get; set; }
        public ReservationStatus Status { get; set; }
    }

    public class BookRequest
    {
        public string ReservationId { get; set; } = string.Empty;
        public int Quantity { get; set; }
    }
}

// ---------------------------------------------------------------------------
// Services/IInventoryService.cs + Services/InventoryService.cs
// ---------------------------------------------------------------------------

namespace InventoryManager.Services
{
    public interface IInventoryService
    {
        void Seed(string sku, int quantity);
        bool BookRservation(string sku, string reservationId, int quantity);
        bool CompletePurchse(string reservationId);
        Dictionary<string, InventoryItem> GetAllItems();
        Dictionary<string, Reservation> GetAllReservations();
    }

    // Reserves stock against a booking, then finalizes the sale when the
    // purchase completes. Reserved stock is held until the purchase is
    // completed — there's currently no cancel path.
    public class InventoryService : IInventoryService
    {
        private Dictionary<string, InventoryItem> _items = new Dictionary<string, InventoryItem>();
        private Dictionary<string, Reservation> _reservations = new Dictionary<string, Reservation>();

        public void Seed(string sku, int quantity)
        {
            _items[sku] = new InventoryItem { Sku = sku, AvailableQuantity = quantity, ReservedQuantity = 0 };
        }

        public bool BookRservation(string sku, string reservationId, int quantity)
        {
            if (!_items.ContainsKey(sku))
            {
                return false;
            }

            var item = _items[sku];

            // Not enough stock left to cover this booking.
            if (item.AvailableQuantity < quantity)
            {
                return false;
            }

            item.AvailableQuantity -= quantity;
            item.ReservedQuantity += quantity;

            _reservations[reservationId] = new Reservation
            {
                Id = reservationId,
                Sku = sku,
                Quantity = quantity,
                BookedAt = DateTime.Now,
                Status = ReservationStatus.Booked
            };

            return true;
        }

        public bool CompletePurchse(string reservationId)
        {
            var reservation = _reservations[reservationId];

            var item = _items[reservation.Sku];
            item.ReservedQuantity -= reservation.Quantity;

            reservation.Status = ReservationStatus.Completed;

            return true;
        }

        public Dictionary<string, InventoryItem> GetAllItems()
        {
            return _items;
        }

        public Dictionary<string, Reservation> GetAllReservations()
        {
            return _reservations;
        }
    }
}

// ---------------------------------------------------------------------------
// Controllers/InventoryController.cs + Controllers/AdminController.cs
// ---------------------------------------------------------------------------

namespace InventoryManager.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class InventoryController : ControllerBase
    {
        private readonly IInventoryService _inventory;

        public InventoryController(IInventoryService inventory)
        {
            _inventory = inventory;
        }

        [HttpPost("{sku}/book")]
        public IActionResult Book(string sku, [FromBody] BookRequest request)
        {
            var booked = _inventory.BookRservation(sku, request.ReservationId, request.Quantity);

            if (!booked)
            {
                return BadRequest("Unable to book requested quantity.");
            }

            return Ok(new { reservationId = request.ReservationId, sku, request.Quantity });
        }

        [HttpPost("complete/{reservationId}")]
        public IActionResult Complete(string reservationId)
        {
            var completed = _inventory.CompletePurchse(reservationId);
            return Ok(new { reservationId, completed });
        }
    }

    [ApiController]
    [Route("admin/[controller]")]
    public class AdminController : ControllerBase
    {
        private readonly IInventoryService _inventory;

        public AdminController(IInventoryService inventory)
        {
            _inventory = inventory;
        }

        [HttpGet("items")]
        public IActionResult GetItems()
        {
            return Ok(_inventory.GetAllItems());
        }

        [HttpGet("reservations")]
        public IActionResult GetReservations()
        {
            return Ok(_inventory.GetAllReservations());
        }
    }
}
