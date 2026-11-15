using System;

namespace EgorLin.Storage.Serializer
{
	public interface ISerializerSaveWarmup
	{
		void Warmup(Type stateType);
	}
}
