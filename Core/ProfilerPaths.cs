using System;
using System.IO;

namespace OniProfiler.Core
{
	public static class ProfilerPaths
	{
		public static string GetOutputDirectory()
		{
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Klei", "OxygenNotIncluded", "OniProfiler");
		}
	}
}
