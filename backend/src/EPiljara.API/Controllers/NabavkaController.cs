using EPiljara.Application.Features.Nabavka;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EPiljara.API.Controllers;

/// <summary>Otkupni listovi po gazdinstvu — dokumenti koje gazdinstvo potpisuje pri predaji robe.</summary>
[Authorize(Roles = "Admin")]
public class NabavkaController : ApiControllerBase
{
    [HttpGet("admin/otkupni-listovi")]
    public async Task<IActionResult> OtkupniListovi([FromQuery] int godina, [FromQuery] int sedmica) =>
        EnvelopeList(await Mediator.Send(new GetOtkupniListoviQuery(godina, sedmica)));

    /// <summary>Pravi otkupne listove koji nedostaju za zaključanu sedmicu (posao to radi sam).</summary>
    [HttpPost("admin/otkupni-listovi")]
    public async Task<IActionResult> NapraviOtkupneListove([FromBody] NapraviOtkupneListoveRequest body) =>
        Envelope(new { napravljeno = await Mediator.Send(new NapraviOtkupneListoveCommand(body.Godina, body.Sedmica)) });

    [HttpPost("admin/otkupni-listovi/{id:guid}/osvjezi")]
    public async Task<IActionResult> Osvjezi(Guid id) =>
        Envelope(await Mediator.Send(new OsvjeziOtkupniListCommand(id)));

    [HttpPut("admin/otkupni-listovi/{id:guid}/primljeno")]
    public async Task<IActionResult> UnesiPrimljeno(Guid id, [FromBody] UnesiPrimljenoInput input) =>
        Envelope(await Mediator.Send(new UnesiPrimljenoCommand(id, input)));

    /// <summary>Ostatak robe poslije dostava sedmice: redovi nabavke te sedmice sa predlogom.</summary>
    [HttpGet("admin/ostatak-robe")]
    public async Task<IActionResult> Ostatak([FromQuery] int godina, [FromQuery] int sedmica) =>
        Envelope(await Mediator.Send(new GetUnosOstatkaQuery(godina, sedmica)));

    [HttpPut("admin/ostatak-robe")]
    public async Task<IActionResult> SacuvajOstatak([FromQuery] int godina, [FromQuery] int sedmica,
        [FromBody] SacuvajOstatakInput input) =>
        Envelope(await Mediator.Send(new SacuvajOstatakCommand(godina, sedmica, input)));

    /// <summary>Pregled ostatka pred dalju distribuciju: uredno (otpisano 0) ili otpis dijela/cijelog.</summary>
    [HttpPut("admin/ostatak-robe/{id:guid}/pregled")]
    public async Task<IActionResult> PregledajOstatak(Guid id, [FromBody] PregledOstatkaInput input)
    {
        await Mediator.Send(new PregledajOstatakCommand(id, input));
        return NoContent();
    }
}

public record NapraviOtkupneListoveRequest(int Godina, int Sedmica);
