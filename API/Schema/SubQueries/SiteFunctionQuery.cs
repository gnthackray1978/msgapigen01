using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.Tasks;
using HotChocolate;
using HotChocolate.Types;
using MSGSharedData.Data.Services.interfaces.services;
using MSGSharedData.Domain.Entities.NonPersistent;
using MSGSharedData.Domain.Entities.NonPersistent.SiteMetaData;

namespace Api.Schema.SubQueries
{
    [ExtendObjectType("Query")]
    public class SiteFunctionQuery 
    {
        //public Task<SiteFunction> single([Service] IFunctionListRepositoryrepository, int id)
        //{
        //    return repository.GetAsync(id);
        //}

        public Task<Results<SiteFunction>> searchSiteFunction( [Service] IFunctionListRepository repository,
             ClaimsPrincipal currentUser, int? appId)
        {

            currentUser = currentUser ?? new ClaimsPrincipal();

            var claims = currentUser.Claims.Where(c => c.Type == ClaimTypes.NameIdentifier)
                .ToList();

            Debug.WriteLine($"Current User: {currentUser.Identity?.Name}, Claims Count: {claims.Count}");

            if(!claims.Any() ) {
                return Task.FromResult(new Results<SiteFunction>
                {
                    Error = "User is not authenticated.",
                    rows = new List<SiteFunction>(),
                    Page =0,
                    total_pages =0,
                    total_rows =0
            
                });
            }


            if (appId == null || appId == 0)
            {
                return repository.ListAsync(currentUser);
            }
            else
            {
                return repository.ListAsync(appId.Value, currentUser);
            }
        }
         
    }
}