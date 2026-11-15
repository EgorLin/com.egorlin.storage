using System;
using System.Collections.Generic;
using EgorLin.Storage.StateMigrations;

namespace EgorLin.Storage.Save
{
	[Serializable]
	public class SaveDocument
	{
		public const int CurrentFormatVersion = 1;

		public string SaveId = Guid.NewGuid().ToString();
		public int FormatVersion = CurrentFormatVersion;
		public long BinaryTimestampUtc;

		public Dictionary<string, string> MapStates = new();
		public Dictionary<string, StateMigration> MapMigration = new();
	}
}
