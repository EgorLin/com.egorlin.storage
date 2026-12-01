namespace EgorLin.Storage.Controllers
{
	public interface IControllerSave
	{
		void Initialize();
		void Tick();
		void Flush();
	}
}
