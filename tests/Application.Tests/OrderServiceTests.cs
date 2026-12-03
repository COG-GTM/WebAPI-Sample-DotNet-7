using Application.Dtos;
using Application.Service;
using Infrastructure.Repositories;

namespace Application.Tests
{
    public class OrderServiceTests
    {
        private static OrderService NewService() => new(new InMemoryOrderRepository());

        private static CreateOrderRequest ValidRequest() => new()
        {
            CustomerId = Guid.NewGuid(),
            Currency = "USD",
            Lines = new() { new OrderLineDto { Sku = "SKU-1", Quantity = 1, UnitPrice = 10m } }
        };

        [Theory]
        [InlineData("confirmed", true)]
        [InlineData("cancelled", true)]
        [InlineData("shipped", false)]
        [InlineData("delivered", false)]
        public async Task Pending_Order_Transitions(string target, bool allowed)
        {
            var service = NewService();
            var order = (await service.Create(ValidRequest())).Value!;

            var result = await service.UpdateStatus(order.Id, new PatchOrderRequest { Status = target });

            Assert.Equal(allowed, result.IsSuccess);
        }

        [Fact]
        public async Task Status_Is_Case_Sensitive_Like_Play()
        {
            var service = NewService();
            var order = (await service.Create(ValidRequest())).Value!;

            var result = await service.UpdateStatus(order.Id, new PatchOrderRequest { Status = "Confirmed" });

            Assert.False(result.IsSuccess);
            Assert.Equal("validation_failed", result.Error!.Code);
        }

        [Fact]
        public async Task Total_Uses_Bankers_Rounding()
        {
            var request = ValidRequest();
            request.Lines = new() { new OrderLineDto { Sku = "SKU-1", Quantity = 1, UnitPrice = 0.125m } };

            var order = (await NewService().Create(request)).Value!;

            Assert.Equal(0.12m, order.TotalAmount);
        }
    }
}
