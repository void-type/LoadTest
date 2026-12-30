using CsvHelper;

namespace LoadTest.Csv;

public class UriListConverter : ICsvConverter<List<Uri>>
{
    private const string Separator = "; ";

    public List<Uri> Read(CsvReader reader, int index)
    {
        return [.. reader.GetString(index).Split(Separator, StringSplitOptions.RemoveEmptyEntries).Select(x => new Uri(x))];
    }

    public void Write(CsvWriter writer, List<Uri> value)
    {
        writer.WriteField(string.Join(Separator, value));
    }
}
