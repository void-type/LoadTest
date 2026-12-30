using CsvHelper;

namespace LoadTest.Csv;

public class StringListConverter : ICsvConverter<List<string>>
{
    private const string Separator = "; ";

    public List<string> Read(CsvReader reader, int index)
    {
        return [.. reader.GetString(index).Split(Separator, StringSplitOptions.RemoveEmptyEntries)];
    }

    public void Write(CsvWriter writer, List<string> value)
    {
        writer.WriteField(string.Join(Separator, value));
    }
}
