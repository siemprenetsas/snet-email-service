using Core.Modules.Tenants;
using Core.Shared.Http;
using Core.Shared.Pagination;

namespace UnitTests.Shared.Http;

public sealed class SchemaNamesTests
{
    [Fact]
    public void For_NestedType_PrefixesDeclaringType()
    {
        SchemaNames.For(typeof(CreateTenant.Request)).ShouldBe("CreateTenantRequest");
    }

    [Fact]
    public void For_GenericType_JoinsArgumentsWithOf()
    {
        SchemaNames.For(typeof(CursorPage<ListTenants.Item>)).ShouldBe("CursorPageOfListTenantsItem");
    }
}
