using System;
using System.IO;

namespace OniProfiler.Core
{
	public static class ProfilerPaths
	{
		public static string GetOutputDirectory()
		{
			string location = typeof(ProfilerPaths).Assembly.Location;
			if (!string.IsNullOrEmpty(location))
			{
				string directoryName = Path.GetDirectoryName(location);
				if (!string.IsNullOrEmpty(directoryName))
				{
					return directoryName;
				}
			}
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Klei", "OxygenNotIncluded", "mods", "dev", "OniProfiler");
		}
	}
}
