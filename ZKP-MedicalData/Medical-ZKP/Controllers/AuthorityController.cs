using Medical_ZKP.Models;
using Medical_ZKP.Services;
using Microsoft.AspNetCore.Mvc;

namespace Medical_ZKP.Controllers;

[ApiController]
[Route("api/optimised/zkp/authorities")]
public class AuthorityController : ControllerBase
{
    private readonly AuthorityRegistry _registry;

    public AuthorityController(AuthorityRegistry registry) => _registry = registry;

    [HttpGet]
    public IActionResult List() => Ok(_registry.List());

    [HttpPost]
    public IActionResult Trust([FromBody] TrustAuthorityRequest req)
    {
        try
        {
            return Ok(_registry.Trust(req.AuthorityId, req.PublicKeyB64));
        }
        catch (Exception ex)
        {
            return BadRequest($"Invalid authority public key: {ex.Message}");
        }
    }

    [HttpDelete("{fingerprint}")]
    public IActionResult Untrust(string fingerprint) =>
        _registry.Untrust(fingerprint) ? NoContent() : NotFound();
}
