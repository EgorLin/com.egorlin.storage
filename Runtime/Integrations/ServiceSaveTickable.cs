using EgorLin.DIsolated.LifeCycle;

namespace EgorLin.Storage.Services
{
    public class ServiceSaveTickable : ILateTickable
    {
        private readonly IServiceSave _serviceSave;

        public ServiceSaveTickable(IServiceSave serviceSave)
        {
            _serviceSave = serviceSave;
        }

        public void LateTick()
        {
            _serviceSave.Tick();
        }
    }
}
