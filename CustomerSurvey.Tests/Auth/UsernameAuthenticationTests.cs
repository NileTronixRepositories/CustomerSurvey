using System.Text.Json;
using CustomerSurvey.Api.Contracts.Auth;
using CustomerSurvey.Api.Contracts.BranchAreas;
using CustomerSurvey.Api.Contracts.BranchUsers;
using CustomerSurvey.Api.Contracts.Operators;
using CustomerSurvey.Application.Features.Auth.Command.Login;
using CustomerSurvey.Application.Features.BranchAreas.Command.CreateBranchArea;
using CustomerSurvey.Application.Features.BranchAreas.Command.UpdateBranchArea;
using CustomerSurvey.Application.Features.Branches.Command.CreateBranchAdmin;
using CustomerSurvey.Application.Features.BranchUsers.Command.CreateBranchUser;
using CustomerSurvey.Application.Features.BranchUsers.Command.UpdateBranchUser;
using CustomerSurvey.Application.Features.Departments.Command.CreateDepartmentAdmin;
using CustomerSurvey.Application.Features.FlagOfficers;
using CustomerSurvey.Application.Features.Operators.Command.CreateOperator;
using CustomerSurvey.Application.Features.Operators.Command.UpdateOperator;
using CustomerSurvey.Application.Features.SuperAdmins.Command.CreateSuperAdmin;
using CustomerSurvey.Domain.Enums;
using CustomerSurvey.Domain.Identity;
using FluentValidation;
using Xunit;

namespace CustomerSurvey.Tests.Auth;

public sealed class UsernameAuthenticationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData(" \t\r\n ", null)]
    [InlineData("  Mixed@Example.COM ", "mixed@example.com")]
    public void EmailIsNormalizedOnCreationSeedingAndUpdate(string? email, string? expected)
    {
        var user = ApplicationUser.Create(" user ", email, "User", null, null, "hash", UserType.Operator, Guid.NewGuid());
        Assert.Equal("user", user.UserName);
        Assert.Equal(expected, user.Email);
        Assert.Equal(expected, ApplicationUser.CreateSeededSuperAdmin(Guid.NewGuid(), "admin", email, "Admin").Email);
        user.UpdateProfile("User", null, "existing@example.com", null);
        user.UpdateProfile("User", null, email, null);
        Assert.Equal(expected, user.Email);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData(" \t ", true)]
    [InlineData(" Mixed@Example.com ", true)]
    [InlineData("invalid", false)]
    public void EmailValidationIsConditionalAcrossAccountFlows(string? email, bool accepted)
    {
        CheckEmailValidators(email, accepted);
    }

    [Fact]
    public void EmailLengthIsLimitedAcrossAccountFlows()
    {
        var address = new string('a', 188) + "@example.com";
        Assert.Equal(200, address.Length);
        CheckEmailValidators(address, accepted: true);
        CheckEmailValidators("a" + address, accepted: false);
    }

    [Fact]
    public void LoginValidatesUsernameLengthAndRejectsTheLegacyRequest()
    {
        var validator = new LoginCommandValidator();
        var oldRequest = JsonSerializer.Deserialize<LoginRequest>(
            """{"userNameOrEmail":"operator01","password":"Password123"}""", JsonOptions)!;
        Assert.False(validator.Validate(new LoginCommand { UserName = oldRequest.UserName, Password = oldRequest.Password }).IsValid);

        var request = new LoginCommand { UserName = "user@example.com", Password = "Password123" };
        Assert.True(validator.Validate(request).IsValid);
        Assert.True(validator.Validate(request with { UserName = new string('a', 100) }).IsValid);
        Assert.False(validator.Validate(request with { UserName = new string('a', 101) }).IsValid);
    }

    [Theory]
    [InlineData("""{"nameEn":"Updated"}""", null)]
    [InlineData("""{"nameEn":"Updated","email":null}""", null)]
    [InlineData("""{"nameEn":"Updated","email":""}""", "")]
    [InlineData("""{"nameEn":"Updated","email":"   "}""", "   ")]
    public void ProfileRequestsBindOmittedAndExplicitEmailValues(string json, string? expected)
    {
        Assert.Equal(expected, JsonSerializer.Deserialize<UpdateBranchUserRequest>(json, JsonOptions)!.Email);
        Assert.Equal(expected, JsonSerializer.Deserialize<UpdateOperatorRequest>(json, JsonOptions)!.Email);
        Assert.Equal(expected, JsonSerializer.Deserialize<UpdateBranchAreaRequest>(json, JsonOptions)!.Email);
        Assert.Equal(expected, JsonSerializer.Deserialize<FlagOfficerProfile>(json, JsonOptions)!.Email);
    }

    private static void CheckEmailValidators(string? email, bool accepted)
    {
        Check(new CreateSuperAdminCommandValidator(), new CreateSuperAdminCommand { Email = email });
        Check(new CreateBranchAdminCommandValidator(), new CreateBranchAdminCommand { Email = email });
        Check(new CreateBranchUserCommandValidator(), new CreateBranchUserCommand { Email = email });
        Check(new CreateDepartmentAdminCommandValidator(), new CreateDepartmentAdminCommand { Email = email });
        Check(new CreateOperatorCommandValidator(), new CreateOperatorCommand { Email = email });
        Check(new CreateBranchAreaCommandValidator(), new CreateBranchAreaCommand { Email = email });
        Check(new UpdateBranchUserCommandValidator(), new UpdateBranchUserCommand { Email = email });
        Check(new UpdateOperatorCommandValidator(), new UpdateOperatorCommand { Email = email });
        Check(new UpdateBranchAreaCommandValidator(), new UpdateBranchAreaCommand { Email = email });
        Check(new FlagOfficerProfileValidator(), new FlagOfficerProfile("Officer", null, email, null));

        void Check<T>(IValidator<T> validator, T command)
            => Assert.Equal(accepted, validator.Validate(command, options => options.IncludeProperties("Email")).IsValid);
    }
}

