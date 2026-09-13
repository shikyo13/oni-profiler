using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OniProfiler.Reporting
{
	internal struct CsvTagAggregate
	{
		public string Tag;

		public int Count;

		public double MaxValue;
	}

	internal sealed class CsvTable
	{
		private readonly Dictionary<string, int> columnIndexes;

		private readonly string[][] rows;

		public int RowCount => rows.Length;

		public string[][] Rows => rows;

		private CsvTable(Dictionary<string, int> columnIndexes, string[][] rows)
		{
			this.columnIndexes = columnIndexes;
			this.rows = rows;
		}

		public static CsvTable Load(string path)
		{
			if (string.IsNullOrEmpty(path))
			{
				throw new ArgumentException("CSV path is required", nameof(path));
			}

			List<string[]> records = Parse(File.ReadAllText(path));
			if (records.Count == 0)
			{
				throw new InvalidDataException("CSV is empty");
			}

			string[] headers = records[0];
			Dictionary<string, int> indexes = new Dictionary<string, int>(headers.Length, StringComparer.Ordinal);
			for (int i = 0; i < headers.Length; i++)
			{
				if (string.IsNullOrEmpty(headers[i]))
				{
					throw new InvalidDataException($"CSV header {i + 1} is empty");
				}
				if (indexes.ContainsKey(headers[i]))
				{
					throw new InvalidDataException("CSV contains duplicate header: " + headers[i]);
				}
				indexes.Add(headers[i], i);
			}

			string[][] dataRows = new string[records.Count - 1][];
			for (int i = 1; i < records.Count; i++)
			{
				string[] row = records[i];
				if (row.Length != headers.Length)
				{
					throw new InvalidDataException($"CSV row {i + 1} has {row.Length} columns; expected {headers.Length}");
				}
				dataRows[i - 1] = row;
			}
			return new CsvTable(indexes, dataRows);
		}

		public bool HasColumn(string columnName)
		{
			return columnIndexes.ContainsKey(columnName);
		}

		public string Get(string[] row, string columnName)
		{
			if (!columnIndexes.TryGetValue(columnName, out int index))
			{
				throw new InvalidDataException("CSV column is missing: " + columnName);
			}
			return row[index];
		}

		public bool TryGet(string[] row, string columnName, out string value)
		{
			if (columnIndexes.TryGetValue(columnName, out int index))
			{
				value = row[index];
				return true;
			}
			value = null;
			return false;
		}

		public double? AverageDouble(string columnName)
		{
			if (!columnIndexes.TryGetValue(columnName, out int index))
			{
				return null;
			}
			double total = 0.0;
			int count = 0;
			for (int i = 0; i < rows.Length; i++)
			{
				if (TryParseObservedDouble(rows[i][index], columnName, i, out double value))
				{
					total += value;
					count++;
				}
			}
			return count > 0 ? (double?)(total / count) : null;
		}

		public double? MaxDouble(string columnName)
		{
			if (!columnIndexes.TryGetValue(columnName, out int index))
			{
				return null;
			}
			double maximum = double.MinValue;
			bool observed = false;
			for (int i = 0; i < rows.Length; i++)
			{
				if (TryParseObservedDouble(rows[i][index], columnName, i, out double value))
				{
					maximum = Math.Max(maximum, value);
					observed = true;
				}
			}
			return observed ? (double?)maximum : null;
		}

		public double? SumDouble(string columnName)
		{
			if (!columnIndexes.TryGetValue(columnName, out int index))
			{
				return null;
			}
			double total = 0.0;
			bool observed = false;
			for (int i = 0; i < rows.Length; i++)
			{
				if (TryParseObservedDouble(rows[i][index], columnName, i, out double value))
				{
					total += value;
					observed = true;
				}
			}
			return observed ? (double?)total : null;
		}

		public double? WeightedAverage(string valueColumn, string weightColumn)
		{
			if (!columnIndexes.TryGetValue(valueColumn, out int valueIndex)
				|| !columnIndexes.TryGetValue(weightColumn, out int weightIndex))
			{
				return null;
			}

			double weightedTotal = 0.0;
			double totalWeight = 0.0;
			for (int i = 0; i < rows.Length; i++)
			{
				bool hasValue = TryParseObservedDouble(rows[i][valueIndex], valueColumn, i, out double value);
				bool hasWeight = TryParseObservedDouble(rows[i][weightIndex], weightColumn, i, out double weight);
				if (hasValue != hasWeight)
				{
					throw new InvalidDataException($"CSV row {i + 2} has incomplete {valueColumn}/{weightColumn} values");
				}
				if (hasValue && weight > 0.0)
				{
					weightedTotal += value * weight;
					totalWeight += weight;
				}
			}
			return totalWeight > 0.0 ? (double?)(weightedTotal / totalWeight) : null;
		}

		public int? CountGreaterThan(string columnName, double threshold)
		{
			if (!columnIndexes.TryGetValue(columnName, out int index))
			{
				return null;
			}
			int count = 0;
			for (int i = 0; i < rows.Length; i++)
			{
				if (TryParseObservedDouble(rows[i][index], columnName, i, out double value) && value > threshold)
				{
					count++;
				}
			}
			return count;
		}

		public int? CountContains(string columnName, string value)
		{
			if (!columnIndexes.TryGetValue(columnName, out int index))
			{
				return null;
			}
			int count = 0;
			for (int i = 0; i < rows.Length; i++)
			{
				if (rows[i][index].IndexOf(value, StringComparison.Ordinal) >= 0)
				{
					count++;
				}
			}
			return count;
		}

		public double? MaxTaggedDouble(string columnName, string tag)
		{
			double? maximum = null;
			foreach (CsvTagAggregate item in TaggedValues(columnName))
			{
				if (item.Tag.IndexOf(tag, StringComparison.Ordinal) >= 0
					&& (!maximum.HasValue || item.MaxValue > maximum.Value))
				{
					maximum = item.MaxValue;
				}
			}
			return maximum;
		}

		public double? SumTaggedDouble(string columnName, string tag)
		{
			if (!columnIndexes.TryGetValue(columnName, out int index))
			{
				return null;
			}
			double total = 0.0;
			bool observed = false;
			for (int i = 0; i < rows.Length; i++)
			{
				foreach (KeyValuePair<string, double> tagged in ParseTaggedField(rows[i][index], columnName, i))
				{
					if (tagged.Key.IndexOf(tag, StringComparison.Ordinal) >= 0)
					{
						total += tagged.Value;
						observed = true;
					}
				}
			}
			return observed ? (double?)total : null;
		}

		public double? MaxTaggedSum(string columnName, string tag)
		{
			if (!columnIndexes.TryGetValue(columnName, out int index))
			{
				return null;
			}
			double maximum = 0.0;
			bool observed = false;
			for (int i = 0; i < rows.Length; i++)
			{
				double rowTotal = 0.0;
				bool rowObserved = false;
				foreach (KeyValuePair<string, double> tagged in ParseTaggedField(rows[i][index], columnName, i))
				{
					if (tagged.Key.IndexOf(tag, StringComparison.Ordinal) >= 0)
					{
						rowTotal += tagged.Value;
						rowObserved = true;
					}
				}
				if (rowObserved)
				{
					maximum = observed ? Math.Max(maximum, rowTotal) : rowTotal;
					observed = true;
				}
			}
			return observed ? (double?)maximum : null;
		}

		public List<CsvTagAggregate> TaggedMax(string columnName, int maxCount)
		{
			List<CsvTagAggregate> values = TaggedValues(columnName);
			values.Sort((CsvTagAggregate a, CsvTagAggregate b) => Math.Abs(b.MaxValue).CompareTo(Math.Abs(a.MaxValue)));
			if (values.Count > maxCount)
			{
				values.RemoveRange(maxCount, values.Count - maxCount);
			}
			return values;
		}

		public List<CsvTagAggregate> TextCounts(string columnName, int maxCount)
		{
			Dictionary<string, CsvTagAggregate> counts = new Dictionary<string, CsvTagAggregate>(StringComparer.Ordinal);
			if (!columnIndexes.TryGetValue(columnName, out int index))
			{
				return new List<CsvTagAggregate>();
			}
			for (int i = 0; i < rows.Length; i++)
			{
				if (string.IsNullOrEmpty(rows[i][index]))
				{
					continue;
				}
				string[] entries = rows[i][index].Split('|');
				for (int j = 0; j < entries.Length; j++)
				{
					string text = entries[j];
					int separator = text.IndexOf('=');
					if (separator >= 0 && separator < text.Length - 1)
					{
						text = text.Substring(separator + 1);
					}
					text = text.Trim();
					if (text.Length == 0)
					{
						continue;
					}
					if (!counts.TryGetValue(text, out CsvTagAggregate aggregate))
					{
						aggregate.Tag = text;
					}
					aggregate.Count++;
					counts[text] = aggregate;
				}
			}
			List<CsvTagAggregate> result = new List<CsvTagAggregate>(counts.Values);
			result.Sort((CsvTagAggregate a, CsvTagAggregate b) => b.Count.CompareTo(a.Count));
			if (result.Count > maxCount)
			{
				result.RemoveRange(maxCount, result.Count - maxCount);
			}
			return result;
		}

		private List<CsvTagAggregate> TaggedValues(string columnName)
		{
			Dictionary<string, CsvTagAggregate> aggregates = new Dictionary<string, CsvTagAggregate>(StringComparer.Ordinal);
			if (!columnIndexes.TryGetValue(columnName, out int index))
			{
				return new List<CsvTagAggregate>();
			}
			for (int i = 0; i < rows.Length; i++)
			{
				foreach (KeyValuePair<string, double> tagged in ParseTaggedField(rows[i][index], columnName, i))
				{
					if (!aggregates.TryGetValue(tagged.Key, out CsvTagAggregate aggregate))
					{
						aggregate.Tag = tagged.Key;
					}
					aggregate.Count++;
					if (aggregate.Count == 1 || Math.Abs(tagged.Value) > Math.Abs(aggregate.MaxValue))
					{
						aggregate.MaxValue = tagged.Value;
					}
					aggregates[tagged.Key] = aggregate;
				}
			}
			return new List<CsvTagAggregate>(aggregates.Values);
		}

		private static IEnumerable<KeyValuePair<string, double>> ParseTaggedField(string value, string columnName, int rowIndex)
		{
			if (string.IsNullOrEmpty(value))
			{
				yield break;
			}
			string[] entries = value.Split('|');
			for (int i = 0; i < entries.Length; i++)
			{
				int separator = entries[i].LastIndexOf(':');
				if (separator <= 0 || separator >= entries[i].Length - 1
					|| !TryParseFinite(entries[i].Substring(separator + 1), out double parsed))
				{
					throw new InvalidDataException($"CSV row {rowIndex + 2} has malformed tagged value in {columnName}");
				}
				yield return new KeyValuePair<string, double>(entries[i].Substring(0, separator), parsed);
			}
		}

		private static bool TryParseObservedDouble(string value, string columnName, int rowIndex, out double parsed)
		{
			if (string.IsNullOrEmpty(value))
			{
				parsed = 0.0;
				return false;
			}
			if (!TryParseFinite(value, out parsed))
			{
				throw new InvalidDataException($"CSV row {rowIndex + 2} has invalid numeric value in {columnName}");
			}
			return true;
		}

		private static bool TryParseFinite(string value, out double parsed)
		{
			return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
				&& !double.IsNaN(parsed) && !double.IsInfinity(parsed);
		}

		private static List<string[]> Parse(string text)
		{
			List<string[]> records = new List<string[]>();
			List<string> record = new List<string>();
			StringBuilder field = new StringBuilder();
			bool inQuotes = false;
			bool afterQuote = false;
			bool fieldStarted = false;
			bool recordStarted = false;
			int line = 1;

			for (int i = 0; i < text.Length; i++)
			{
				char current = text[i];
				if (inQuotes)
				{
					if (current == '"')
					{
						if (i + 1 < text.Length && text[i + 1] == '"')
						{
							field.Append('"');
							i++;
						}
						else
						{
							inQuotes = false;
							afterQuote = true;
						}
					}
					else
					{
						field.Append(current);
						if (current == '\n' || current == '\r' && (i + 1 >= text.Length || text[i + 1] != '\n'))
						{
							line++;
						}
					}
					continue;
				}

				if (afterQuote && current != ',' && current != '\r' && current != '\n')
				{
					throw new InvalidDataException($"CSV line {line} contains characters after a closing quote");
				}
				if (current == '"')
				{
					if (fieldStarted || field.Length > 0)
					{
						throw new InvalidDataException($"CSV line {line} contains a quote in an unquoted field");
					}
					inQuotes = true;
					fieldStarted = true;
					recordStarted = true;
				}
				else if (current == ',')
				{
					record.Add(field.ToString());
					field.Clear();
					fieldStarted = false;
					afterQuote = false;
					recordStarted = true;
				}
				else if (current == '\r' || current == '\n')
				{
					if (current == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
					{
						i++;
					}
					record.Add(field.ToString());
					records.Add(record.ToArray());
					record.Clear();
					field.Clear();
					fieldStarted = false;
					afterQuote = false;
					recordStarted = false;
					line++;
				}
				else
				{
					field.Append(current);
					fieldStarted = true;
					recordStarted = true;
				}
			}

			if (inQuotes)
			{
				throw new InvalidDataException($"CSV line {line} has an unterminated quoted field");
			}
			if (recordStarted || fieldStarted || afterQuote || record.Count > 0)
			{
				record.Add(field.ToString());
				records.Add(record.ToArray());
			}
			return records;
		}
	}
}
