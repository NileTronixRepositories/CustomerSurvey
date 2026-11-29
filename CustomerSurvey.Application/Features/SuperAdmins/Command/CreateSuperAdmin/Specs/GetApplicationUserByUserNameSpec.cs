using BuildingBlock.Domain.Specification;
using CustomerSurvey.Domain.Identity;

namespace CustomerSurvey.Application.Features.SuperAdmins.Command.CreateSuperAdmin.Specs
{
    internal sealed class GetApplicationUserByUserNameSpec : Specification<ApplicationUser>
    {
        public GetApplicationUserByUserNameSpec(string userName)
        {
            AddCriteria(x => x.UserName == userName);
        }
    }
}
