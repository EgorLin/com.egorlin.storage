using EgorLin.Storage.Save;

namespace EgorLin.Storage.Serializer
{
    /// <summary>
    /// Serializer that can write a save document while reusing the already
    /// serialized state fragments instead of serializing them again.
    /// </summary>
    public interface ISerializerSaveDocument
    {
        string SerializeDocument(SaveDocument document);

        SaveDocument DeserializeDocument(string raw);
    }
}
