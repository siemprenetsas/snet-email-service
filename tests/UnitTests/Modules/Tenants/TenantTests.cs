using Core.Modules.Tenants;

namespace UnitTests.Modules.Tenants;

public sealed class TenantTests
{
    [Fact]
    public void Create_WithValidName_TrimsAndStartsActive()
    {
        Guid planId = Guid.CreateVersion7();

        var result = Tenant.Create("  Acme  ", planId);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Name.ShouldBe("Acme");
        result.Value.PlanId.ShouldBe(planId);
        result.Value.Status.ShouldBe(TenantStatus.Active);
        result.Value.IsActive.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankName_ReturnsNameRequired(string name) =>
        Tenant.Create(name, Guid.CreateVersion7()).Error.ShouldBe(TenantErrors.NameRequired);

    [Fact]
    public void Create_WithTooLongName_ReturnsNameTooLong() =>
        Tenant.Create(new string('x', Tenant.NameMaxLength + 1), Guid.CreateVersion7()).Error.ShouldBe(TenantErrors.NameTooLong);

    [Fact]
    public void CreateTenantValidator_WithInvalidAdminEmail_FailsOnAdminEmail()
    {
        var result = new CreateTenant.Validator().Validate(new CreateTenant.Request("Acme", Guid.CreateVersion7(), "x"));

        result.Errors.ShouldContain(e => e.PropertyName == nameof(CreateTenant.Request.AdminEmail));
    }
}
