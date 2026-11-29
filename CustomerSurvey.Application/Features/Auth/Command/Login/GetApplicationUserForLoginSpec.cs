using BuildingBlock.Domain.Specification;
using CustomerSurvey.Domain.Identity;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CustomerSurvey.Application.Features.Auth.Command.Login
{
    internal sealed class GetApplicationUserForLoginSpec : Specification<ApplicationUser>
    {
        public GetApplicationUserForLoginSpec(string userName)
        {
            var value = userName.Trim();

            AddCriteria(x =>
                x.IsActive &&
                x.UserName == value);
        }
    }
}