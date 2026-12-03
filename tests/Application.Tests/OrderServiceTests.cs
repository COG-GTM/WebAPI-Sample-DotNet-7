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
            [Fact]
        public async Task Stale_Status_Update_Is_Rejected_As_Conflict()
        {
            var repository = new InMemoryOrderRepository();
            var service = new OrderService(repository);
            var created = (await service.Create(ValidRequest())).Value!;
            await service.UpdateStatus(created.Id, new PatchOrderRequest { Status = "confirmed" });
            var stale = (await repository.GetById(created.Id))!;
            await service.UpdateStatus(created.Id, new PatchOrderRequest { Status = "shipped" });

            stale.Status = Domain.Entities.OrderStatus.Cancelled;
            var saved = await repository.Update(stale, Domain.Entities.OrderStatus.Confirmed);

            Assert.False(saved);
            Assert.Equal("shipped", (await service.GetById(created.Id)).Value!.Status);
        }
            [Fact]
        public async Task Lost_Status_Race_Returns_Concurrent_Modification()
        {
            var repository = new LosingRaceRepository();
            var service = new OrderService(repository);
            var created = (await service.Create(ValidRequest())).Value!;

            var result = await service.UpdateStatus(created.Id, new PatchOrderRequest { Status = "confirmed" });

            Assert.False(result.IsSuccess);
            Assert.Equal(Application.Service.Interfaces.OrderErrorKind.Conflict, result.ErrorKind);
            Assert.Equal("concurrent_modification", result.Error!.Code);
        }

        private sealed class LosingRaceRepository : Domain.Interfaces.IOrderRepository
        {
            private readonly InMemoryOrderRepository _inner = new();
            public Task<(IReadOnlyList<Domain.Entities.Order> Items, int Total)> List(Domain.Entities.OrderStatus? status, int limit, int offset) =>
                _inner.List(status, limit, offset);
            public Task<Domain.Entities.Order?> GetById(Guid id) => _inner.GetById(id);
            public Task<Domain.Entities.Order> Add(Domain.Entities.Order order) => _inner.Add(order);
            public Task<bool> Update(Domain.Entities.Order order, Domain.Entities.OrderStatus expectedStatus) => Task.FromResult(false);
        }
}
}
