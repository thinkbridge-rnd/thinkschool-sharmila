using Microsoft.AspNetCore.Mvc;
using OrderApi.Exceptions;
using OrderApi.Models;
using OrderApi.Services;

namespace OrderApi.Controllers;

/// <summary>
/// Thin HTTP layer: read the request, call the service, turn the result into a status code.
/// No business rules and no database code live here any more.
/// </summary>
[ApiController]
[Route("api/orders")]
public class OrderController : ControllerBase
{
    private readonly IOrderService _orderService;
    private readonly ILogger<OrderController> _logger;

    public OrderController(IOrderService orderService, ILogger<OrderController> logger)
    {
        _orderService = orderService;
        _logger = logger;
    }

    [HttpPost]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<OrderResponse>> CreateOrder(
        [FromBody] CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var order = await _orderService.CreateOrderAsync(request, cancellationToken);
            return CreatedAtAction(nameof(GetOrder), new { id = order.OrderId }, order);
        }
        catch (OrderValidationException ex)
        {
            // Narrow catch: only "the client sent an order we can't accept".
            // Anything unexpected is NOT caught here - it goes to the global
            // exception handler in Program.cs, which logs it and returns a 500.
            _logger.LogWarning("Order rejected for customer {CustomerId}: {Errors}",
                request.CustomerId, ex.Errors);

            return ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { ["order"] = ex.Errors.ToArray() })
            {
                Status = StatusCodes.Status400BadRequest
            });
        }
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrderResponse>> GetOrder(int id, CancellationToken cancellationToken)
    {
        var order = await _orderService.GetOrderAsync(id, cancellationToken);
        return order is null ? NotFound() : Ok(order);
    }
}
