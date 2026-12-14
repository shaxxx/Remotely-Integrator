using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Remotely.Server.Auth;
using Remotely.Server.Hubs;
using Remotely.Server.Services;
using Remotely.Shared.Enums;
using Remotely.Shared.Models;
using System;
using System.Text;
using System.Threading.Tasks;

// For more information on enabling Web API for empty projects, visit https://go.microsoft.com/fwlink/?LinkID=397860

namespace Remotely.Server.API
{
    [Route("api/[controller]")]
    [ApiController]
    public class ScriptResultsController : ControllerBase
    {
        private readonly IDataService _dataService;
        private readonly IEmailSenderEx _emailSender;

        public ScriptResultsController(IDataService dataService, IEmailSenderEx emailSenderEx)
        {
            _dataService = dataService;
            _emailSender = emailSenderEx;
        }


        // GET: api/<controller>
        [HttpGet]
        [ServiceFilter(typeof(ApiAuthorizationFilter))]
        public ActionResult DownloadAll()
        {
            Request.Headers.TryGetValue("OrganizationID", out var orgID);

            var commandResults = _dataService.GetAllCommandResults(orgID);
            var content = System.Text.Json.JsonSerializer.Serialize(commandResults);
            return File(Encoding.UTF8.GetBytes(content), "application/octet-stream", "ScriptHistory.json");       
        }

        [HttpGet("{scriptId}")]
        [ServiceFilter(typeof(ApiAuthorizationFilter))]
        public FileResult DownloadResults(string scriptId)
        {
            Request.Headers.TryGetValue("OrganizationID", out var orgID);

            var commandResult = _dataService.GetScriptResult(scriptId, orgID);
            var content = System.Text.Json.JsonSerializer.Serialize(commandResult);
            return File(Encoding.UTF8.GetBytes(content), "application/octet-stream", "ScriptResults.json");
        }


        // GET: api/ScriptResults/Device/{deviceId}?marker=...
        // Only the device's rows whose script contains the marker. API callers poll this for their own
        // command instead of DownloadAll, whose answer grows with the whole organisation's history.
        [HttpGet("Device/{deviceId}")]
        [ServiceFilter(typeof(ApiAuthorizationFilter))]
        public ActionResult<ScriptResult[]> GetForDevice(string deviceId, [FromQuery] string marker)
        {
            if (string.IsNullOrWhiteSpace(marker))
            {
                return BadRequest("The marker query parameter is required.");
            }

            Request.Headers.TryGetValue("OrganizationID", out var orgID);

            return _dataService.GetScriptResultsForDevice(orgID, deviceId, marker);
        }


        [HttpPost]
        [ServiceFilter(typeof(ExpiringTokenFilter))]
        public async Task<ScriptResult> Post([FromBody] ScriptResult result)
        {
            _dataService.AddOrUpdateScriptResult(result);

            // Agents report an API command to AgentHub.ScriptResultViaApi with the request ID alone,
            // which does not bind to that hub method, so ExecuteCommand never learned of the result and
            // answered 404 after 30 s.  The result carries the request ID, so it is recorded here.
            if (result.InputType == ScriptInputType.Api &&
                !string.IsNullOrWhiteSpace(result.SenderConnectionID) &&
                !string.IsNullOrWhiteSpace(result.ID))
            {
                AgentHub.ApiScriptResults.Set(result.SenderConnectionID, result.ID, DateTimeOffset.Now.AddHours(1));
            }

            if (result.HadErrors && result.SavedScriptId.HasValue)
            {
                var savedScript = await _dataService.GetSavedScript(result.SavedScriptId.Value);
                if (savedScript.GenerateAlertOnError)
                {
                    await _dataService.AddAlert(result.DeviceID,
                        result.OrganizationID,
                        $"Alert triggered while running script {savedScript.Name}.",
                        string.Join("\n", result.ErrorOutput));
                }

                if (savedScript.SendEmailOnError)
                {
                    var device = _dataService.GetDevice(result.DeviceID);

                    if (!string.IsNullOrWhiteSpace(device.DeviceGroupID))
                    {
                        device.DeviceGroup = await _dataService.GetDeviceGroup(device.DeviceGroupID);
                    }

                    await _emailSender.SendEmailAsync(savedScript.SendErrorEmailTo,
                        "Script Run Alert",
                        $"An alert was triggered while running script {savedScript.Name} on device {device.DeviceName}. <br /><br />" +
                            $"Device ID: {device.ID} <br /> " +
                            $"Device Name: {device.DeviceName} <br /> " +
                            $"Device Alias: {device.Alias} <br /> " +
                            $"Device Group (if any): {device.DeviceGroup?.Name} <br /> " +

                            $"Error Output: <br /> <br /> " +
                            $"{string.Join("<br /> <br />", result.ErrorOutput)}");
                }
            }

            if (result.ScriptRunId.HasValue)
            {
                await _dataService.AddScriptResultToScriptRun(result.ID, result.ScriptRunId.Value);
            }

            return result;
        }
    }
}
