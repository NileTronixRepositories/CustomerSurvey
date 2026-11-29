using System.Text.Json;
using BuildingBlock.Application.Abstraction.Security;
using BuildingBlock.Domain.Results;
using BuildingBlock.Domain.SharedDto;
using BuildingBlock.Infrastracture.Service;
using CustomerSurvey.Application.Features.Auth.Command.ChangePassword;
using CustomerSurvey.Application.Features.Auth.Command.Login;
using CustomerSurvey.Application.Features.Auth.Command.ResetUserPassword;
using CustomerSurvey.Application.Features.Auth.Command.SelectBranch;
using CustomerSurvey.Application.Features.BranchAreas.Command.CreateBranchArea;
using CustomerSurvey.Application.Features.BranchAreas.Command.UpdateBranchArea;
using CustomerSurvey.Application.Features.BranchAreas.Query.GetBranchAreasPagination;
using CustomerSurvey.Application.Features.Branches.Command.CreateBranchAdmin;
using CustomerSurvey.Application.Features.BranchUsers;
using CustomerSurvey.Application.Features.BranchUsers.Command.CreateBranchUser;
using CustomerSurvey.Application.Features.BranchUsers.Command.UpdateBranchUser;
using CustomerSurvey.Application.Features.BranchUsers.Query.GetBranchUsersPagination;
using CustomerSurvey.Application.Features.Departments.Command.CreateDepartmentAdmin;
using CustomerSurvey.Application.Features.FlagOfficers;
using CustomerSurvey.Application.Features.Operators.Command.CreateOperator;
using CustomerSurvey.Application.Features.Operators.Command.UpdateOperator;
using CustomerSurvey.Application.Features.Operators.Query.GetOperatorsPagination;
using CustomerSurvey.Application.Features.SuperAdmins.Command.CreateSuperAdmin;
using CustomerSurvey.Application.Options;
using CustomerSurvey.Application.Shared.BranchScope;
using CustomerSurvey.Domain.Entities;
using CustomerSurvey.Domain.Identity;
using CustomerSurvey.infrastructure.Options;
using CustomerSurvey.infrastructure.Seeders;
using CustomerSurvey.infrastructure.Services.Token;
using CustomerSurvey.Tests.Reports;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using AccountType = CustomerSurvey.Domain.Enums.UserType;
using FlagStore = CustomerSurvey.Tests.ResponseFlags.ResponseFlagsSqlTests.FlagStore;

namespace CustomerSurvey.Tests.Auth;

public sealed class UsernameAuthenticationSqlTests
{
    private const string SharedEmail = "shared@example.com";
    private const string Password = "InitialPassword123";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [SqlHistoryFact]
    public async Task AccountFlowsSupportOptionalAndSharedEmail()
    {
        await using var store = await FlagStore.CreateAsync();
        var db = store.Db;
        var admin = new TestCurrentUser(store.Admin.Id);
        var branch = Branch.Create("Identity test branch", null, "IDENTITY", null, store.Admin.Id);
        var otherBranch = Branch.Create("Unassigned branch", null, "UNASSIGNED", null, store.Admin.Id);
        db.AddRange(branch, otherBranch);
        await db.SaveChangesAsync();

        var users = store.Read<ApplicationUser>();
        var userWriter = store.Write<ApplicationUser>();
        var superAdmins = store.Read<SuperAdmin>();
        var roles = store.Read<Role>();
        var roleWriter = store.Write<UserRole>();
        var branchAdmins = store.Read<BranchAdmin>();
        var branches = store.Read<Branch>();
        var branchUsers = store.Read<BranchUser>();
        var branchAreas = store.Read<BranchArea>();
        var branchAssignments = store.Read<BranchAreaBranch>();
        var departmentAdmins = store.Read<DepartmentAdmin>();
        var departments = store.Read<Department>();
        var operators = store.Read<Operator>();
        var officers = store.Read<FlagOfficer>();
        var rolePermissions = store.Read<RolePermission>();
        var userRoles = store.Read<UserRole>();

        var createSuperAdmin = new CreateSuperAdminCommandHandler(admin, superAdmins, store.Write<SuperAdmin>(),
            users, userWriter, roles, roleWriter, new PasswordService(), store.Unit);
        var createBranchAdmin = new CreateBranchAdminCommandHandler(superAdmins, branches, users, userWriter,
            branchAdmins, store.Write<BranchAdmin>(), roles, roleWriter, admin, store.Unit);
        var createDepartmentAdmin = new CreateDepartmentAdminCommandHandler(superAdmins, departments, users, userWriter,
            store.Write<DepartmentAdmin>(), roles, roleWriter, admin, store.Unit);
        var createOperator = new CreateOperatorCommandHandler(users, userWriter, superAdmins, departmentAdmins,
            departments, store.Write<Operator>(), roles, roleWriter, admin, store.Unit);
        var createBranchArea = new CreateBranchAreaCommandHandler(admin, superAdmins, branches, users, userWriter,
            store.Write<BranchArea>(), store.Write<BranchAreaBranch>(), roles, roleWriter, store.Unit);
        var scope = store.Scope(store.Admin.Id);
        var createFlagOfficer = new CreateFlagOfficerHandler(scope, departments, users, roles,
            userWriter, store.Write<FlagOfficer>(), roleWriter, store.Unit);
        var branchRole = await db.Set<Role>().SingleAsync(x => x.Name == BranchUserAssignableRoles.TemplateEditor);

        foreach (var (suffix, input, expected) in new (string, string?, string?)[]
        {
            ("none", null, null),
            ("shared", "  SHARED@EXAMPLE.COM  ", SharedEmail)
        })
        {
            CheckEmail(await createSuperAdmin.Handle(new CreateSuperAdminCommand
            {
                UserName = "super-admin-" + suffix, NameEn = "Super Admin", Password = Password, Email = input
            }, default), expected);
            var branchAdmin = CheckEmail(await createBranchAdmin.Handle(new CreateBranchAdminCommand
            {
                BranchId = branch.Id, UserName = "branch-admin-" + suffix, NameEn = "Branch Admin", Password = Password, Email = input
            }, default), expected);
            var branchActor = new TestCurrentUser(branchAdmin.ApplicationUserId);
            var branchScope = new CurrentBranchScopeResolver(branchActor, branchAdmins, branchUsers, branchAreas, branchAssignments);
            var createBranchUser = new CreateBranchUserCommandHandler(branchAdmins, users, userWriter, store.Write<BranchUser>(),
                roles, roleWriter, branchScope, branchActor, store.Unit);
            CheckEmail(await createBranchUser.Handle(new CreateBranchUserCommand
            {
                UserName = "branch-user-" + suffix, NameEn = "Branch User", Password = Password, Email = input, RoleIds = [branchRole.Id]
            }, default), expected);
            CheckEmail(await createDepartmentAdmin.Handle(new CreateDepartmentAdminCommand
            {
                DepartmentId = store.Department.Id, UserName = "department-admin-" + suffix,
                NameEn = "Department Admin", Password = Password, Email = input
            }, default), expected);
            CheckEmail(await createOperator.Handle(new CreateOperatorCommand
            {
                DepartmentId = store.Department.Id, UserName = "operator-" + suffix, NameEn = "Operator", Password = Password, Email = input
            }, default), expected);
            CheckEmail(await createBranchArea.Handle(new CreateBranchAreaCommand
            {
                BranchIds = [branch.Id], UserName = "branch-area-" + suffix, NameEn = "Branch Area", Password = Password, Email = input
            }, default), expected);
            CheckEmail(await createFlagOfficer.Handle(new CreateFlagOfficerCommand(store.Department.Id, "flag-officer-" + suffix,
                Password, new FlagOfficerProfile("Flag Officer", null, input, null)), default), expected);
        }

        var operatorWithSharedEmail = await db.Set<ApplicationUser>().SingleAsync(x => x.UserName == "operator-shared");
        var operatorWithoutEmail = await db.Set<ApplicationUser>().SingleAsync(x => x.UserName == "operator-none");
        var branchAreaUser = await db.Set<ApplicationUser>().SingleAsync(x => x.UserName == "branch-area-none");
        var officer = await db.Set<ApplicationUser>().SingleAsync(x => x.UserName == "flag-officer-shared");
        var jwtOptions = Options.Create(new JwtOption
        {
            Secret = new string('s', 40), Issuer = "IdentitySqlTests", Audience = "IdentitySqlTests", ExpiryMinutes = 10
        });
        var jwt = new JwtProvider(jwtOptions);
        ITokenReader reader = new JwtReader(jwtOptions);
        var passwordPolicy = Options.Create(new PasswordPolicyOptions());
        var login = new LoginCommandHandler(users, userRoles, rolePermissions, superAdmins, branchAdmins,
            branchUsers, branchAreas, branchAssignments, departmentAdmins, operators, officers, jwt, passwordPolicy);

        async Task<TokenInfoDto> LogIn(string userName, string password = Password)
            => reader.ReadFromBearer(Success(await login.Handle(new LoginCommand { UserName = userName, Password = password }, default)).Token);

        async Task CheckInvalidCredentials(string userName, string password = Password)
        {
            var result = await login.Handle(new LoginCommand { UserName = userName, Password = password }, default);
            Assert.Equal("Auth.Login.InvalidCredentials", Assert.Single(result.Errors).Code);
        }

        Assert.Equal(operatorWithSharedEmail.Id, (await LogIn("  operator-shared  ")).UserId);
        Assert.Equal(officer.Id, (await LogIn("flag-officer-shared")).UserId);
        var withoutEmail = await LogIn("operator-none");
        Assert.Equal(operatorWithoutEmail.Id, withoutEmail.UserId);
        Assert.Null(withoutEmail.Email);
        await CheckInvalidCredentials(SharedEmail);

        var matchingUsername = CheckEmail(await createOperator.Handle(new CreateOperatorCommand
        {
            DepartmentId = store.Department.Id, UserName = SharedEmail, NameEn = "Email-shaped username", Password = "OtherPassword123"
        }, default), null);
        await CheckInvalidCredentials(SharedEmail);
        Assert.Equal(matchingUsername.ApplicationUserId, (await LogIn(SharedEmail, "OtherPassword123")).UserId);

        var firstToken = Success(await login.Handle(new LoginCommand { UserName = branchAreaUser.UserName, Password = Password }, default));
        var initialClaims = reader.ReadFromBearer(firstToken.Token);
        Assert.True(firstToken.RequiresBranchSelection);
        Assert.True(firstToken.FirstLoginFlag);
        Assert.Equal(branch.Id, Assert.Single(firstToken.Branches!).Id);
        Assert.Equal(branchAreaUser.Id, initialClaims.UserId);
        Assert.Null(initialClaims.ActiveBranchId);
        Assert.Null(initialClaims.Email);
        Assert.NotEmpty(initialClaims.Permissions);
        var selectBranch = new SelectBranchCommandHandler(new BranchAreaCurrentUser(initialClaims), branches, branchAreas,
            branchAssignments, userRoles, rolePermissions, jwt);
        var forbidden = await selectBranch.Handle(new SelectBranchCommand { BranchId = otherBranch.Id }, default);
        Assert.Equal("Auth.SelectBranch.SelectedBranchNotAllowed", Assert.Single(forbidden.Errors).Code);
        var selected = Success(await selectBranch.Handle(new SelectBranchCommand { BranchId = branch.Id }, default));
        var scopedClaims = reader.ReadFromBearer(selected.Token);
        Assert.Equal(branch.Id, scopedClaims.ActiveBranchId);
        Assert.Equal(branchAreaUser.Id, scopedClaims.UserId);
        Assert.Null(scopedClaims.Email);
        Assert.Equal(initialClaims.Role, scopedClaims.Role);
        Assert.Equal(initialClaims.Permissions.ToArray(), scopedClaims.Permissions.ToArray());
        var scopedUser = new BranchAreaCurrentUser(scopedClaims);
        Assert.Equal(branch.Id, Success(await new CurrentBranchScopeResolver(scopedUser, branchAdmins, branchUsers,
            branchAreas, branchAssignments).ResolveAsync()).BranchId);

        var flagQueries = new FlagOfficerQueryHandlers(scope, officers, rolePermissions);
        var secondOfficer = CheckEmail(await createFlagOfficer.Handle(new CreateFlagOfficerCommand(store.Department.Id,
            "another-flag-officer", Password, new FlagOfficerProfile("Other Officer", null, SharedEmail, null)), default), SharedEmail);
        var matches = Success(await flagQueries.Handle(new GetFlagOfficersQuery { SearchText = SharedEmail }, default));
        Assert.Equal(2, matches.Data.Count());
        Assert.All(matches.Data, row => Assert.Equal(SharedEmail, row.Email));
        var flagWithoutEmail = Assert.Single(Success(await flagQueries.Handle(
            new GetFlagOfficersQuery { SearchText = "flag-officer-none" }, default)).Data);
        Assert.Null(flagWithoutEmail.Email);
        Assert.Null(Success(await flagQueries.Handle(new GetFlagOfficerQuery(flagWithoutEmail.FlagOfficerId), default)).Email);
        Assert.Null(Assert.Single(await branchAreas.ListAsync(new GetBranchAreasPaginationSpec(
            new SearchParameters { SearchText = branchAreaUser.UserName }))).Email);
        Assert.Null(Assert.Single(await branchUsers.ListAsync(new GetBranchUsersPaginationSpec(
            branch.Id, new SearchParameters { SearchText = "branch-user-none" }))).Email);
        Assert.Null(Assert.Single(await operators.ListAsync(new GetOperatorsPaginationSpec(
            new SearchParameters { SearchText = "operator-none" }, store.Department.Id))).Email);

        var reset = new ResetUserPasswordCommandHandler(users, userWriter, superAdmins, branchAdmins, branchAreas,
            departmentAdmins, branchUsers, operators, officers, admin, store.Unit);
        var resetRequest = new ResetUserPasswordCommand
        {
            ApplicationUserId = officer.Id, NewPassword = "ChangedPassword123", ConfirmNewPassword = "ChangedPassword123"
        };
        Success(await reset.Handle(resetRequest, default));
        await CheckInvalidCredentials(officer.UserName);
        Assert.Equal(officer.Id, (await LogIn(officer.UserName, resetRequest.NewPassword)).UserId);
        Assert.Equal(secondOfficer.ApplicationUserId, (await LogIn("another-flag-officer")).UserId);
        Success(await reset.Handle(resetRequest with { ApplicationUserId = operatorWithoutEmail.Id }, default));
        var changePassword = new ChangePasswordCommandHandler(users, new TestCurrentUser(operatorWithoutEmail.Id), store.Unit, passwordPolicy);
        var changeRequest = new ChangePasswordCommand
        {
            ApplicationUserId = operatorWithoutEmail.Id, NewPassword = "UpdatedPassword123", ConfirmNewPassword = "UpdatedPassword123"
        };
        Success(await changePassword.Handle(changeRequest, default));
        Assert.Equal(operatorWithoutEmail.Id, (await LogIn(operatorWithoutEmail.UserName, changeRequest.NewPassword)).UserId);

        var branchAdminUserId = await db.Set<ApplicationUser>().Where(x => x.UserName == "branch-admin-none").Select(x => x.Id).SingleAsync();
        var branchUserId = await db.Set<ApplicationUser>().Where(x => x.UserName == "branch-user-none").Select(x => x.Id).SingleAsync();
        var operatorId = await db.Set<Operator>().Where(x => x.ApplicationUserId == operatorWithoutEmail.Id).Select(x => x.Id).SingleAsync();
        var branchAreaId = await db.Set<BranchArea>().Where(x => x.ApplicationUserId == branchAreaUser.Id).Select(x => x.Id).SingleAsync();
        var branchAdminActor = new TestCurrentUser(branchAdminUserId);
        var updateBranchScope = new CurrentBranchScopeResolver(branchAdminActor, branchAdmins, branchUsers, branchAreas, branchAssignments);
        var updateBranchUser = new UpdateBranchUserCommandHandler(branchAdmins, branchUsers, users, userWriter, updateBranchScope,
            branchAdminActor, store.Unit);
        var updateOperator = new UpdateOperatorCommandHandler(superAdmins, departmentAdmins, operators, users, userWriter, admin, store.Unit);
        var updateBranchArea = new UpdateBranchAreaCommandHandler(admin, superAdmins, branchAreas, users, userWriter, store.Unit);
        var updateOfficer = new ChangeFlagOfficerHandler(scope, officers, users, store.Unit);
        var editedIds = new[] { branchUserId, operatorWithoutEmail.Id, branchAreaUser.Id, flagWithoutEmail.ApplicationUserId };
        foreach (var email in new[] { " SHARED@EXAMPLE.COM ", null, SharedEmail, "", SharedEmail, "  " })
        {
            var expected = string.IsNullOrWhiteSpace(email) ? null : SharedEmail;
            CheckEmail(await updateBranchUser.Handle(new UpdateBranchUserCommand
            {
                ApplicationUserId = branchUserId, NameEn = "Branch User", Email = email
            }, default), expected);
            CheckEmail(await updateOperator.Handle(new UpdateOperatorCommand
            {
                OperatorId = operatorId, NameEn = "Operator", Email = email
            }, default), expected);
            CheckEmail(await updateBranchArea.Handle(new UpdateBranchAreaCommand
            {
                BranchAreaId = branchAreaId, NameEn = "Branch Area", Email = email
            }, default), expected);
            CheckEmail(await updateOfficer.Handle(new UpdateFlagOfficerCommand(flagWithoutEmail.FlagOfficerId,
                new FlagOfficerProfile("Flag Officer", null, email, null)), default), expected);
            var savedEmails = await db.Set<ApplicationUser>().Where(x => editedIds.Contains(x.Id)).Select(x => x.Email).ToListAsync();
            Assert.Equal(editedIds.Length, savedEmails.Count);
            Assert.All(savedEmails, saved => Assert.Equal(expected, saved));
        }

        operatorWithSharedEmail.Deactivate();
        await db.SaveChangesAsync();
        await CheckInvalidCredentials(operatorWithSharedEmail.UserName);
        var duplicate = await createSuperAdmin.Handle(new CreateSuperAdminCommand
        {
            UserName = operatorWithSharedEmail.UserName.ToUpperInvariant(), NameEn = "Duplicate", Password = Password
        }, default);
        Assert.Equal("SuperAdmins.Create.DuplicateUserName", Assert.Single(duplicate.Errors).Code);
    }

    [SqlHistoryFact]
    public async Task MigrationPreservesAccountsAndRefusesIncompatibleRollback()
    {
        const string previousMigration = "20261115130521_AddOperatorAnswerDurationAndRating1To10";
        const string originalEmail = "  Legacy@Example.COM";
        await using var store = await FlagStore.CreateAsync();
        var db = store.Db;
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(previousMigration);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE [ApplicationUser] SET [Email] = {originalEmail} WHERE [Id] = {store.Admin.Id}");
        await migrator.MigrateAsync();

        var preserved = await db.Set<ApplicationUser>().AsNoTracking().SingleAsync(x => x.Id == store.Admin.Id);
        Assert.Equal(originalEmail, preserved.Email);
        Assert.Equal(store.Admin.UserName, preserved.UserName);
        Assert.Equal(store.Admin.PasswordHash, preserved.PasswordHash);
        Assert.Equal(store.Admin.UserType, preserved.UserType);
        Assert.True(await db.Set<SuperAdmin>().AnyAsync(x => x.ApplicationUserId == preserved.Id));
        await CheckEmailSchema();

        var first = NewUser("no-email-1", null);
        var second = NewUser("no-email-2", null);
        db.AddRange(first, second);
        await db.SaveChangesAsync();
        await CheckRollback(51000);
        Assert.Equal(2, await db.Set<ApplicationUser>().CountAsync(x => x.Email == null));
        db.RemoveRange(first, second);
        await db.SaveChangesAsync();

        var duplicateSeedEmail = NewUser("shared-seed-email", SeedConstants.SuperAdminSeed.Email);
        db.Add(duplicateSeedEmail);
        await db.SaveChangesAsync();
        var seeder = new SuperAdminSeeder(store.Read<ApplicationUser>(), store.Write<ApplicationUser>(),
            store.Read<SuperAdmin>(), store.Write<SuperAdmin>(), store.Unit, NullLogger<SuperAdminSeeder>.Instance);
        await seeder.SeedAsync();
        Assert.Equal(2, await db.Set<ApplicationUser>().CountAsync(x => x.Email == SeedConstants.SuperAdminSeed.Email));

        await CheckRollback(51001);
        Assert.Equal(2, await db.Set<ApplicationUser>().CountAsync(x => x.Email == SeedConstants.SuperAdminSeed.Email));
        db.Add(NewUser(duplicateSeedEmail.UserName, "different@example.com"));
        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(2601, Assert.IsType<SqlException>(duplicate.InnerException).Number);

        ApplicationUser NewUser(string userName, string? email)
            => ApplicationUser.Create(userName, email, userName, null, null, "test-hash", AccountType.Operator, store.Admin.Id);

        async Task CheckRollback(int errorNumber)
        {
            var blocked = await Assert.ThrowsAsync<SqlException>(() => migrator.MigrateAsync(previousMigration));
            Assert.Equal(errorNumber, blocked.Number);
            Assert.Equal(originalEmail, await db.Set<ApplicationUser>().Where(x => x.Id == preserved.Id).Select(x => x.Email).SingleAsync());
            await CheckEmailSchema();
        }

        async Task CheckEmailSchema()
        {
            Assert.Equal(1, await db.Database.SqlQueryRaw<int>("""
                SELECT 1 AS [Value]
                FROM sys.columns AS c
                JOIN sys.indexes AS email_index ON email_index.object_id = c.object_id
                JOIN sys.indexes AS username_index ON username_index.object_id = c.object_id
                WHERE c.object_id = OBJECT_ID(N'ApplicationUser') AND c.name = N'Email'
                    AND c.is_nullable = 1 AND c.max_length = 400
                    AND email_index.name = N'IX_ApplicationUser_Email' AND email_index.is_unique = 0
                    AND username_index.name = N'IX_ApplicationUser_UserName' AND username_index.is_unique = 1
                """).SingleAsync());
        }
    }

    private static T Success<T>(Result<T> result)
    {
        Assert.True(result.IsSuccess, string.Join(", ", result.Errors));
        return result.Value;
    }

    private static T CheckEmail<T>(Result<T> result, string? expected)
    {
        var response = Success(result);
        var json = JsonSerializer.SerializeToElement(response, JsonOptions);
        Assert.Equal(expected, json.GetProperty("email").GetString());
        return response;
    }

    private sealed class BranchAreaCurrentUser(TokenInfoDto token) : ICurrentUser
    {
        public bool IsAuthenticated => true;
        public Guid? UserId => token.UserId;
        public Guid? AccountId => token.AccountId;
        public Guid? ActiveBranchId => token.ActiveBranchId;
        public string? Role => token.Role;
        public UserType UserType => (UserType)(token.UserTypeValue ?? 0);
        public int? UserTypeValue => token.UserTypeValue;
    }
}

