using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LegacyOrders.Data;
using LegacyOrders.Models;
using Microsoft.AspNetCore.Mvc;
namespace LegacyOrders.Controllers
{
    [ApiController]
    [Route("api/orders")]
    public class OrderController : ControllerBase
    {
        private readonly ApplicationDbContext _db;
        public OrderController(ApplicationDbContext db)
        {
            _db = db;
        }
        [HttpPost]
        public async Task<object> CreateOrder([FromBody] CreateOrderRequest request)
        {
            var startedAt = DateTime.UtcNow;
            var errorList = new List<string>();
            var notes = "";
            var customerId = request.CustomerId;
            var orderTotal = 0m;
            var subTotal = 0m;
            var tax = 0m;
            var shipping = 0m;
            var discount = 0m;
            var itemCount = 0;
            var hasBackOrder = false;
            var isVip = false;
            var orderStatus = "Pending";
            var couponWasUsed = false;
            var inventoryUpdated = false;
            var paymentMessage = "Payment has not been processed";
            var createdOrder = new Order();
            var customer = _db.Customers.FirstOrDefault(x => x.Id == customerId);
            if (request == null)
            {
                return new
                {
                    success = false,
                    message = "Request body is required"
                };
            }
            if (customer == null)
            {
                errorList.Add("Customer was not found");
            }
            else
            {
                isVip = customer.IsVip;
                if (customer.IsActive == false)
                {
                    errorList.Add("Customer account is inactive");
                }
                if (customer.CreditHold)
                {
                    errorList.Add("Customer is on credit hold");
                }
            }
            if (request.Items == null)
            {
                errorList.Add("Order items are required");
            }
            if (request.Items != null && request.Items.Count == 0)
            {
                errorList.Add("Add at least one product");
            }
            if (request.Items != null && request.Items.Count > 50)
            {
                errorList.Add("Orders cannot contain more than 50 different items");
            }
            if (errorList.Count > 0)
            {
                return new
                {
                    success = false,
                    message = "Order validation failed",
                    errors = errorList
                };
            }
            var pendingItems = new List<OrderItem>();
            var productNames = "";
            foreach (var line in request.Items)
            {
                if (line == null)
                {
                    errorList.Add("An order line is invalid");
                    continue;
                }
                if (line.ProductId < 1)
                {
                    errorList.Add("Product ID must be greater than zero");
                    continue;
                }
                if (line.Quantity <= 0)
                {
                    errorList.Add("Quantity must be at least one");
                    continue;
                }
                if (line.Quantity > 100)
                {
                    errorList.Add("Quantity cannot be more than 100");
                    continue;
                }
                var product = _db.Products.FirstOrDefault(p => p.Id == line.ProductId);
                if (product == null)
                {
                    errorList.Add("Product " + line.ProductId + " was not found");
                    continue;
                }
                if (product.IsDeleted)
                {
                    errorList.Add(product.Name + " is no longer available");
                    continue;
                }
                if (product.IsActive == false)
                {
                    errorList.Add(product.Name + " is not currently for sale");
                    continue;
                }
                if (product.Price <= 0)
                {
                    errorList.Add(product.Name + " has an invalid price");
                    continue;
                }
                if (product.StockQuantity < line.Quantity - 1)
                {
                    if (product.AllowBackOrder)
                    {
                        hasBackOrder = true;
                        notes += product.Name + " may ship later. ";
                    }
                    else
                    {
                        errorList.Add("Not enough stock for " + product.Name);
                        continue;
                    }
                }
                var currentPrice = product.Price;
                if (line.RequestedPrice.HasValue && line.RequestedPrice.Value > 0)
                {
                    if (customer != null && customer.IsPriceOverrideAllowed)
                    {
                        currentPrice = line.RequestedPrice.Value;
                    }
                    else if (line.RequestedPrice.Value != product.Price)
                    {
                        notes += "Submitted price ignored for " + product.Name + ". ";
                    }
                }
                var rowTotal = currentPrice * line.Quantity;
                subTotal = subTotal + rowTotal;
                itemCount = itemCount + line.Quantity;
                productNames += product.Name + ", ";
                var newItem = new OrderItem();
                newItem.ProductId = product.Id;
                newItem.ProductName = product.Name;
                newItem.Quantity = line.Quantity;
                newItem.UnitPrice = currentPrice;
                newItem.LineTotal = rowTotal;
                pendingItems.Add(newItem);
                if (line.Quantity >= 10)
                {
                    discount += rowTotal * 0.05m;
                }
                else if (line.Quantity >= 5)
                {
                    discount += rowTotal * 0.02m;
                }
                if (product.IsTaxable)
                {
                    tax += rowTotal * 0.0825m;
                }
            }
            if (errorList.Count > 0)
            {
                return new
                {
                    success = false,
                    message = "One or more products could not be added",
                    errors = errorList,
                    warnings = notes
                };
            }
            if (request.CouponCode != null && request.CouponCode.Trim() != "")
            {
                var coupon = _db.Coupons.FirstOrDefault(c =>
                    c.Code.ToLower() == request.CouponCode.ToLower());
                if (coupon != null)
                {
                    if (coupon.IsActive && coupon.ExpiryDate >= DateTime.UtcNow)
                    {
                        if (subTotal >= coupon.MinimumOrderAmount)
                        {
                            if (coupon.DiscountType == "PERCENT")
                            {
                                discount += subTotal * coupon.DiscountValue / 100;
                            }
                            else
                            {
                                discount += coupon.DiscountValue;
                            }
                            coupon.UsageCount = coupon.UsageCount + 1;
                            couponWasUsed = true;
                            _db.SaveChanges();
                        }
                        else
                        {
                            notes += "Coupon minimum was not reached. ";
                        }
                    }
                    else
                    {
                        notes += "Coupon is expired or inactive. ";
                    }
                }
                else
                {
                    notes += "Coupon code was not found. ";
                }
            }
            if (isVip && subTotal > 200)
            {
                discount += subTotal * 0.03m;
            }
            if (subTotal < 75)
            {
                shipping = 9.99m;
            }
            else if (hasBackOrder)
            {
                shipping = 14.99m;
            }
            else
            {
                shipping = 0;
            }
            if (request.ShippingMethod == "EXPRESS")
            {
                shipping += 19.95m;
            }
            orderTotal = subTotal + tax + shipping - discount;
            if (orderTotal < 0)
            {
                orderTotal = 0;
            }
            if (errorList.Count > 0)
            {
                return new
                {
                    success = false,
                    message = "Order could not be submitted",
                    errors = errorList
                };
            }
            createdOrder.CustomerId = customerId;
            createdOrder.CreatedAt = startedAt;
            createdOrder.Status = hasBackOrder ? "BackOrder" : orderStatus;
            createdOrder.SubTotal = subTotal;
            createdOrder.TaxAmount = tax;
            createdOrder.ShippingAmount = shipping;
            createdOrder.DiscountAmount = discount;
            createdOrder.TotalAmount = orderTotal;
            createdOrder.ItemCount = itemCount;
            createdOrder.CouponCode = couponWasUsed ? request.CouponCode : null;
            createdOrder.CustomerEmail = customer.Email;
            createdOrder.CustomerName = customer.FirstName + " " + customer.LastName;
            createdOrder.ShippingAddress = request.ShippingAddress;
            createdOrder.ShippingCity = request.ShippingCity;
            createdOrder.ShippingPostalCode = request.ShippingPostalCode;
            createdOrder.PaymentMethod = request.PaymentMethod;
            createdOrder.OrderItems = pendingItems;
            createdOrder.InternalNote = notes;
            if (request.PaymentMethod == "CARD")
            {
                try
                {
                    var paymentReference = "PAY-" + DateTime.UtcNow.Ticks;
                    createdOrder.PaymentReference = paymentReference;
                    paymentMessage = "Card payment authorized";
                }
                catch
                {
                }
            }
            if (request.PaymentMethod == "INVOICE")
            {
                createdOrder.Status = "AwaitingPayment";
                paymentMessage = "Invoice payment is pending";
            }
            _db.Orders.Add(createdOrder);
            try
            {
                _db.SaveChanges();
                inventoryUpdated = true;
            }
            catch
            {
            }
            if (inventoryUpdated)
            {
                foreach (var line in pendingItems)
                {
                    var product = _db.Products.FirstOrDefault(p => p.Id == line.ProductId);
                    if (product != null)
                    {
                        product.StockQuantity = product.StockQuantity - line.Quantity;
                    }
                }
                try
                {
                    _db.SaveChanges();
                }
                catch
                {
                }
            }
            if (customer != null)
            {
                customer.LastOrderDate = DateTime.UtcNow;
                customer.OrderCount = customer.OrderCount + 1;
                try
                {
                    _db.SaveChanges();
                }
                catch
                {
                }
            }
            return new
            {
                success = true,
                message = "Order created successfully",
                payment = paymentMessage,
                orderId = createdOrder.Id,
                customerId = customerId,
                customerName = createdOrder.CustomerName,
                status = createdOrder.Status,
                productSummary = productNames.TrimEnd(',', ' '),
                itemCount = itemCount,
                subTotal = subTotal,
                tax = tax,
                shipping = shipping,
                discount = discount,
                total = orderTotal,
                createdAt = createdOrder.CreatedAt,
                warnings = notes
            };
        }
    }
    public class CreateOrderRequest
    {
        public int CustomerId { get; set; }
        public List<CreateOrderLineRequest> Items { get; set; }
        public string CouponCode { get; set; }
        public string ShippingMethod { get; set; }
        public string ShippingAddress { get; set; }
        public string ShippingCity { get; set; }
        public string ShippingPostalCode { get; set; }
        public string PaymentMethod { get; set; }
    }
    public class CreateOrderLineRequest
    {
        public int ProductId { get; set; }
        public int Quantity { get; set; }
        public decimal? RequestedPrice { get; set; }
    }
}
