using CsvHelper;

namespace LoadTest.Csv;

/// <summary>
/// Writes the readable form of a URL. By default, CsvHelper writes the percent-encoded form.
/// </summary>
public class UriConverter : ICsvConverter<Uri>
{
    public Uri Read(CsvReader reader, int index)
    {
        return new Uri(reader.GetString(index));
    }

    public void Write(CsvWriter writer, Uri? value)
    {
        writer.WriteField(value?.ToString());
    }
}
