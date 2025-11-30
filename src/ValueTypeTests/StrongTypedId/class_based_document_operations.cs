using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using JasperFx.CodeGeneration;
using JasperFx.Core;
using Marten;
using Marten.Exceptions;
using Marten.Testing.Harness;
using Shouldly;

namespace ValueTypeTests.StrongTypedId;

#region sample_class_based_strong_typed_id

/// <summary>
/// Base class for class-based strongly typed IDs
/// </summary>
[DebuggerDisplay("{Value}")]
public abstract class StrongTypedIdBase : IEquatable<StrongTypedIdBase>
{
    protected StrongTypedIdBase()
    {
        Value = Guid.Empty;
    }

    protected StrongTypedIdBase(Guid value)
    {
        Value = value;
    }

    public Guid Value { get; set; }

    public int CompareTo(StrongTypedIdBase? other) => Value.CompareTo(other!.Value);

    public static bool operator ==(StrongTypedIdBase? a, StrongTypedIdBase? b)
    {
        if (ReferenceEquals(a, null) && ReferenceEquals(b, null))
        {
            return true;
        }

        if (ReferenceEquals(a, null) || ReferenceEquals(b, null))
        {
            return false;
        }

        if (a.IsEmpty())
        {
            return b.IsEmpty();
        }

        if (b.IsEmpty())
        {
            return false;
        }

        return a.Value == b.Value;
    }

    public static bool operator !=(StrongTypedIdBase? a, StrongTypedIdBase? b) => !(a == b);

    public static implicit operator Guid(StrongTypedIdBase id) => id?.Value ?? Guid.Empty;

    public override int GetHashCode() => Value.GetHashCode();

    public override string ToString() => Value.ToString();

    public virtual bool Equals(StrongTypedIdBase? other) => this == other!;

    public override bool Equals(object? obj) => Equals(obj as StrongTypedIdBase);

    public bool IsEmpty() => Value == Guid.Empty;
}

/// <summary>
/// Concrete class-based strongly typed ID for orders
/// </summary>
public class ReferenceTypeOrderId : StrongTypedIdBase
{
    public ReferenceTypeOrderId() : base()
    {
    }

    public ReferenceTypeOrderId(Guid value) : base(value)
    {
    }
}

/// <summary>
/// Another concrete class-based strongly typed ID
/// </summary>
public class ReferenceTypeCustomerId : StrongTypedIdBase
{
    public ReferenceTypeCustomerId() : base()
    {
    }

    public ReferenceTypeCustomerId(Guid value) : base(value)
    {
    }
}

/// <summary>
/// Document using a class-based strongly typed ID
/// </summary>
public class ReferenceTypeOrder
{
    public ReferenceTypeOrderId Id { get; set; }
    public string Name { get; set; }
    public decimal Amount { get; set; }
}

#endregion

public class class_based_document_operations : IDisposable, IAsyncDisposable
{
    private readonly DocumentStore theStore;
    private IDocumentSession theSession;

    public class_based_document_operations()
    {
        theStore = DocumentStore.For(opts =>
        {
            opts.Connection(ConnectionSource.ConnectionString);
            opts.DatabaseSchemaName = "class_typed_id";

            opts.ApplicationAssembly = GetType().Assembly;
            opts.GeneratedCodeMode = TypeLoadMode.Auto;
            opts.GeneratedCodeOutputPath =
                AppContext.BaseDirectory.ParentDirectory().ParentDirectory().ParentDirectory()
                    .AppendPath("Internal", "Generated");
        });

        theSession = theStore.LightweightSession();
    }

    public void Dispose()
    {
        theStore?.Dispose();
        theSession?.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        if (theStore != null)
        {
            await theStore.DisposeAsync();
        }
    }

    [Fact]
    public void store_document_will_assign_the_identity()
    {
        var order = new ReferenceTypeOrder();
        theSession.Store(order);

        // Marten sees that there is no existing identity,
        // so it assigns a new identity
        order.Id.ShouldNotBeNull();
        order.Id.Value.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public async Task store_a_document_smoke_test()
    {
        var order = new ReferenceTypeOrder { Name = "Test Order" };
        theSession.Store(order);

        await theSession.SaveChangesAsync();

        (await theSession.Query<ReferenceTypeOrder>().AnyAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task insert_a_document_smoke_test()
    {
        var order = new ReferenceTypeOrder { Name = "Test Order" };
        theSession.Insert(order);

        await theSession.SaveChangesAsync();

        (await theSession.Query<ReferenceTypeOrder>().AnyAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task update_a_document_smoke_test()
    {
        var order = new ReferenceTypeOrder { Name = "Original" };
        theSession.Insert(order);
        await theSession.SaveChangesAsync();

        order.Name = "Updated";
        await theSession.SaveChangesAsync();

        var loaded = await theSession.LoadAsync<ReferenceTypeOrder>(order.Id);
        loaded.Name.ShouldBe("Updated");
    }

    [Fact]
    public async Task use_within_identity_map()
    {
        var order = new ReferenceTypeOrder { Name = "Test" };
        theSession.Insert(order);
        await theSession.SaveChangesAsync();

        await using var session = theStore.IdentitySession();
        var loaded1 = await session.LoadAsync<ReferenceTypeOrder>(order.Id);
        var loaded2 = await session.LoadAsync<ReferenceTypeOrder>(order.Id);

        loaded1.ShouldBeSameAs(loaded2);
    }

    [Fact]
    public async Task usage_within_dirty_checking()
    {
        var order = new ReferenceTypeOrder { Name = "Original" };
        theSession.Insert(order);
        await theSession.SaveChangesAsync();

        await using var session = theStore.DirtyTrackedSession();
        var loaded1 = await session.LoadAsync<ReferenceTypeOrder>(order.Id);
        loaded1.Name = "Modified";

        await session.SaveChangesAsync();

        var loaded2 = await theSession.LoadAsync<ReferenceTypeOrder>(order.Id);
        loaded2.Name.ShouldBe(loaded1.Name);
    }

    [Fact]
    public async Task load_document()
    {
        var order = new ReferenceTypeOrder { Name = Guid.NewGuid().ToString() };
        theSession.Store(order);

        await theSession.SaveChangesAsync();

        (await theSession.LoadAsync<ReferenceTypeOrder>(order.Id))
            .Name.ShouldBe(order.Name);
    }

    [Fact]
    public async Task load_many_through_linq()
    {
        var order1 = new ReferenceTypeOrder { Name = Guid.NewGuid().ToString() };
        var order2 = new ReferenceTypeOrder { Name = Guid.NewGuid().ToString() };
        var order3 = new ReferenceTypeOrder { Name = Guid.NewGuid().ToString() };
        theSession.Store(order1, order2, order3);

        await theSession.SaveChangesAsync();

        var results = await theSession
            .Query<ReferenceTypeOrder>()
            .Where(x => x.Id.IsOneOf(order1.Id, order2.Id, order3.Id))
            .ToListAsync();

        results.Count.ShouldBe(3);
    }

    [Fact]
    public async Task delete_by_id()
    {
        var order = new ReferenceTypeOrder { Name = Guid.NewGuid().ToString() };
        theSession.Store(order);

        await theSession.SaveChangesAsync();

        theSession.Delete<ReferenceTypeOrder>(order.Id);
        await theSession.SaveChangesAsync();

        (await theSession.LoadAsync<ReferenceTypeOrder>(order.Id))
            .ShouldBeNull();
    }

    [Fact]
    public async Task delete_by_document()
    {
        var order = new ReferenceTypeOrder { Name = Guid.NewGuid().ToString() };
        theSession.Store(order);

        await theSession.SaveChangesAsync();

        theSession.Delete(order);
        await theSession.SaveChangesAsync();

        (await theSession.LoadAsync<ReferenceTypeOrder>(order.Id))
            .ShouldBeNull();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1L)]
    [InlineData("something")]
    public async Task throw_id_mismatch_when_wrong(object id)
    {
        await Should.ThrowAsync<DocumentIdTypeMismatchException>(
            async () => await theSession.LoadAsync<ReferenceTypeOrder>(id));
    }

    [Fact]
    public async Task can_not_use_just_guid_as_id()
    {
        await Should.ThrowAsync<DocumentIdTypeMismatchException>(
            async () => await theSession.LoadAsync<ReferenceTypeOrder>(Guid.NewGuid()));
    }

    [Fact]
    public async Task can_not_use_another_class_based_strong_typed_id_as_id()
    {
        await Should.ThrowAsync<DocumentIdTypeMismatchException>(
            async () => await theSession.LoadAsync<ReferenceTypeOrder>(new ReferenceTypeCustomerId(Guid.NewGuid())));
    }

    [Fact]
    public async Task use_in_LINQ_where_clause()
    {
        var order = new ReferenceTypeOrder { Name = Guid.NewGuid().ToString() };
        theSession.Store(order);

        await theSession.SaveChangesAsync();

        var loaded = await theSession.Query<ReferenceTypeOrder>()
            .FirstOrDefaultAsync(x => x.Id == order.Id);

        loaded.Name.ShouldBe(order.Name);
    }

    [Fact]
    public async Task use_in_LINQ_order_clause()
    {
        var order = new ReferenceTypeOrder { Name = Guid.NewGuid().ToString() };
        theSession.Store(order);

        await theSession.SaveChangesAsync();

        var loaded = await theSession.Query<ReferenceTypeOrder>()
            .OrderBy(x => x.Id)
            .Take(3)
            .ToListAsync();

        loaded.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task use_in_LINQ_select_clause()
    {
        var order = new ReferenceTypeOrder { Name = Guid.NewGuid().ToString() };
        theSession.Store(order);

        await theSession.SaveChangesAsync();

        var loaded = await theSession.Query<ReferenceTypeOrder>()
            .Select(x => x.Id)
            .Take(3)
            .ToListAsync();

        loaded.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task bulk_writing_async()
    {
        ReferenceTypeOrder[] orders =
        [
            new ReferenceTypeOrder { Name = Guid.NewGuid().ToString() },
            new ReferenceTypeOrder { Name = Guid.NewGuid().ToString() },
            new ReferenceTypeOrder { Name = Guid.NewGuid().ToString() },
            new ReferenceTypeOrder { Name = Guid.NewGuid().ToString() },
            new ReferenceTypeOrder { Name = Guid.NewGuid().ToString() }
        ];

        await theStore.BulkInsertDocumentsAsync(orders);
    }
}
