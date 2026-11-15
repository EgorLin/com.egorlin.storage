using EgorLin.Storage.Serializer;

namespace EgorLin.Storage
{
	public interface IStateHandleWarmup
	{
		void Warmup(ISerializerSave serializer);
	}
}
