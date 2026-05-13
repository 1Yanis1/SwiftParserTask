namespace SwiftParser.Api.Models;

public class SwiftUploadResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public long? SavedId { get; set; }
}
