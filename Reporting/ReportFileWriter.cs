using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace OniProfiler.Reporting
{
	internal static class ReportFileWriter
	{
		public static string Write(string outputDirectory, string prefix, string captureId, string contents)
		{
			Directory.CreateDirectory(outputDirectory);
			string identity = string.IsNullOrEmpty(captureId) ? "live" : Sanitize(captureId);
			string timestamp = System.DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
			for (int attempt = 0; attempt < 100; attempt++)
			{
				string suffix = attempt == 0 ? string.Empty : "_" + attempt.ToString(CultureInfo.InvariantCulture);
				string path = Path.Combine(outputDirectory, prefix + "_" + timestamp + "_" + identity + suffix + ".txt");
				try
				{
					using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
					using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false)))
					{
						writer.Write(contents ?? string.Empty);
					}
					return path;
				}
				catch (IOException) when (File.Exists(path))
				{
				}
			}
			throw new IOException("Could not create a unique report file after 100 attempts");
		}

		private static string Sanitize(string value)
		{
			char[] invalid = Path.GetInvalidFileNameChars();
			StringBuilder result = new StringBuilder(Math.Min(value.Length, 80));
			for (int i = 0; i < value.Length && result.Length < 80; i++)
			{
				char current = value[i];
				result.Append(Array.IndexOf(invalid, current) >= 0 ? '_' : current);
			}
			return result.Length > 0 ? result.ToString() : "live";
		}
	}
}
