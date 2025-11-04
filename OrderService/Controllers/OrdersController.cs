using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrderService.Data;
using OrderService.Dtos;
using OrderService.Models;
using OrderService.Services;

namespace OrderService.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class OrdersController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IProductClient _productClient;

        public OrdersController(AppDbContext db, IProductClient productClient)
        {
            _db = db;
            _productClient = productClient;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll() =>
            Ok(await _db.Orders.Include(o => o.Items).ToListAsync());

        [HttpGet("{id}")]
        public async Task<IActionResult> Get(int id)
        {
            var order = await _db.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == id);
            if (order == null) return NotFound();
            return Ok(order);
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateOrderRequest req)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            // Lấy token từ header (nếu muốn truyền cho ProductService)
            var authHeader = Request.Headers["Authorization"].FirstOrDefault();
            var token = authHeader?.StartsWith("Bearer ") == true ? authHeader!["Bearer ".Length..] : null;

            // Sử dụng transaction để đảm bảo atomicity
            using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                var order = new Order
                {
                    CustomerName = req.CustomerName,
                    CustomerEmail = req.CustomerEmail,
                    Status = "pending",
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                decimal total = 0M;
                foreach (var itemReq in req.Items)
                {
                    // Kiểm tra product từ ProductService
                    var prod = await _productClient.GetProductAsync(itemReq.ProductId, token);
                    if (prod == null) return BadRequest($"Product {itemReq.ProductId} not found or product service error.");

                    if (prod.Quantity < itemReq.Quantity)
                        return BadRequest($"Insufficient stock for product {prod.Name} (id={prod.Id}). Available: {prod.Quantity}");

                    var oi = new OrderItem
                    {
                        ProductId = prod.Id,
                        ProductName = prod.Name,
                        Quantity = itemReq.Quantity,
                        UnitPrice = prod.Price,
                        TotalPrice = prod.Price * itemReq.Quantity
                    };
                    order.Items.Add(oi);
                    total += oi.TotalPrice;
                }

                order.TotalAmount = total;
                _db.Orders.Add(order);
                await _db.SaveChangesAsync();

                // Optionally: call ProductService to decrement stock (not shown here) — do by HTTP PATCH or dedicated endpoint
                await tx.CommitAsync();
                return CreatedAtAction(nameof(Get), new { id = order.Id }, order);
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                return StatusCode(500, ex.Message);
            }
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateStatus(int id, [FromBody] string newStatus)
        {
            var order = await _db.Orders.FindAsync(id);
            if (order == null) return NotFound();
            order.Status = newStatus;
            order.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            return NoContent();
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var order = await _db.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == id);
            if (order == null) return NotFound();
            _db.OrderItems.RemoveRange(order.Items);
            _db.Orders.Remove(order);
            await _db.SaveChangesAsync();
            return NoContent();
        }
    }
}
