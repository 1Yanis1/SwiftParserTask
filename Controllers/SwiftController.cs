using Microsoft.AspNetCore.Mvc;
using SwiftParser.Api.Data;
using SwiftParser.Api.Models;
using SwiftParser.Api.Parsing;

namespace SwiftParser.Api.Controllers;

[ApiController]
[Route("api/swift")]
public class SwiftController : ControllerBase
{
    private Parsing.SwiftParser _parser;
    private DatabaseRepository _repository;
    private ILogger<SwiftController> _logger;

    public SwiftController(Parsing.SwiftParser parser, DatabaseRepository repository, ILogger<SwiftController> logger)
    {
        _parser = parser;
        _repository = repository;
        _logger = logger;
    }

    [HttpPost("upload")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<SwiftUploadResponse>> Upload(IFormFile file)
    {
        try
        {
            _logger.LogInformation("File uploaded");

            if (file == null || file.Length == 0)
            {
                return BadRequest(new SwiftUploadResponse
                {
                    Success = false,
                    Message = "No file was uploaded or the file is empty."
                });
            }

            using Stream stream = file.OpenReadStream();
            using StreamReader reader = new StreamReader(stream);
            string raw = await reader.ReadToEndAsync();

            SwiftParseResult parseResult = _parser.Parse(raw);
            if (!parseResult.Success || parseResult.Record == null)
            {
                return BadRequest(new SwiftUploadResponse
                {
                    Success = false,
                    Message = parseResult.Error ?? "Parse failed."
                });
            }

            long id = await _repository.InsertAsync(parseResult.Record);
            return Ok(new SwiftUploadResponse
            {
                Success = true,
                Message = "MT103 message parsed and saved successfully.",
                SavedId = id
            });
        }
        catch (Exception ex)
        {
            _logger.LogInformation("Error");
            return StatusCode(500, new SwiftUploadResponse
            {
                Success = false,
                Message = ex.Message
            });
        }
    }
}
