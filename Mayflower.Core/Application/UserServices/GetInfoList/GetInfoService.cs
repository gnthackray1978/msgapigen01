using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LoggingLib;
using FTMContextNet.Application.Models.Read;
using FTMContextNet.Application.Mapping;
using MSGIdent;
using MediatR;
using FTMContextNet.Data.Repositories.TreeAnalysis;

namespace FTMContextNet.Application.UserServices.GetInfoList
{
    public class GetInfoService : IRequestHandler<GetInfoServiceQuery, InfoModel>
    {
        private readonly Ilog _iLog;
        private readonly IPersistedCacheRepository _persistedCacheRepository;
        private readonly IReadModelMapper _iMapper;
        private readonly IAuth _auth;

        public GetInfoService(IPersistedCacheRepository persistedCacheRepository,
            Ilog outputHandlerp, IReadModelMapper iMapper, IAuth auth)
        {
            _iLog = outputHandlerp;
            _persistedCacheRepository = persistedCacheRepository;
            _iMapper = iMapper;
            _auth = auth;
        }
         

        public async Task<InfoModel> Handle(GetInfoServiceQuery request, CancellationToken cancellationToken)
        {
            _iLog.WriteLine("Refreshed Person Info", 1);

            var infoModal = new InfoModel();

             await Task.Run(()=> infoModal = _iMapper.Map(_persistedCacheRepository.GetInfo(_auth.GetUser())), cancellationToken);
           
            return infoModal;
        }


    }
}
