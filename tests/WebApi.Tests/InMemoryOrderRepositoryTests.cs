using Domain.Entities;
using Infrastructure.Repositories;

namespace WebApi.Tests
{
    public class InMemoryOrderRepositoryTests
    {
        [Fact]
        public async Task Update_With_Stale_Version_Is_Rejected_And_Keeps_First_Write()
        {
            var repository = new InMemoryOrderRepository();
            var id = Guid.NewGuid();
            await repository.Add(new Order { Id = id, CustomerId = "c", Currency = "USD", Items = new() { new OrderLine { Sku = "A", Quantity = 1, UnitPrice = 1 } } });

            var confirm = (await repository.GetById(id))!;
            var replaceItems = (await repository.GetById(id))!;
            confirm.Status = OrderStatus.Confirmed;
            replaceItems.Items = new() { new OrderLine { Sku = "B", Quantity = 2, UnitPrice = 3 } };

            Assert.True(await repository.Update(confirm));
            Assert.False(await repository.Update(replaceItems));

            var stored = (await repository.GetById(id))!;
            Assert.Equal(OrderStatus.Confirmed, stored.Status);
            Assert.Equal("A", Assert.Single(stored.Items).Sku);
            Assert.Equal(1, stored.Version);
        }

        [Fact]
        public async Task Update_Unknown_Order_Returns_False()
        {
            Assert.False(await new InMemoryOrderRepository().Update(new Order { Id = Guid.NewGuid() }));
        }
    }
}
