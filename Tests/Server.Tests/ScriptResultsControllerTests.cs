using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Remotely.Server.Auth;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Remotely.Server.API;
using Remotely.Server.Hubs;
using Remotely.Server.Services;
using Remotely.Shared.Enums;
using Remotely.Shared.Models;
using System;
using System.Threading.Tasks;

namespace Remotely.Tests
{
    [TestClass]
    public class ScriptResultsControllerTests
    {
        [TestMethod]
        public async Task Post_ApiResult_IsRecordedForExecuteCommand()
        {
            var requestId = Guid.NewGuid().ToString();

            await CreateController().Post(new ScriptResult
            {
                ID = "result-1",
                InputType = ScriptInputType.Api,
                SenderConnectionID = requestId
            });

            Assert.IsTrue(AgentHub.ApiScriptResults.TryGetValue(requestId, out var resultId));
            Assert.AreEqual("result-1", resultId);
        }

        [TestMethod]
        public async Task Post_TerminalResult_IsNotRecorded()
        {
            var connectionId = Guid.NewGuid().ToString();

            await CreateController().Post(new ScriptResult
            {
                ID = "result-2",
                InputType = ScriptInputType.Terminal,
                SenderConnectionID = connectionId
            });

            Assert.IsFalse(AgentHub.ApiScriptResults.TryGetValue(connectionId, out _));
        }

        [TestMethod]
        public void GetForDevice_ReturnsTheDataServiceRowsForTheHeaderOrganization()
        {
            var row = new ScriptResult { ID = "result-3", DeviceID = "device-1" };
            var dataService = new Mock<IDataService>();
            dataService.Setup(x => x.GetScriptResultsForDevice("org-1", "device-1", "Bmarker"))
                .Returns(new[] { row });

            var controller = CreateController(dataService.Object, organizationId: "org-1");
            var response = controller.GetForDevice("device-1", "Bmarker");

            CollectionAssert.AreEqual(new[] { row }, response.Value);
            dataService.Verify(x => x.GetScriptResultsForDevice("org-1", "device-1", "Bmarker"), Times.Once);
        }

        [TestMethod]
        public void GetForDevice_WithoutMarker_IsBadRequestAndDoesNotQuery()
        {
            var dataService = new Mock<IDataService>();
            var controller = CreateController(dataService.Object, organizationId: "org-1");

            Assert.IsInstanceOfType(controller.GetForDevice("device-1", "").Result, typeof(BadRequestObjectResult));
            Assert.IsInstanceOfType(controller.GetForDevice("device-1", null).Result, typeof(BadRequestObjectResult));
            dataService.Verify(x => x.GetScriptResultsForDevice(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [TestMethod]
        public void GetForDevice_RouteAndAuthorization()
        {
            var method = typeof(ScriptResultsController).GetMethod(nameof(ScriptResultsController.GetForDevice));

            var get = (HttpGetAttribute)Attribute.GetCustomAttribute(method, typeof(HttpGetAttribute));
            Assert.AreEqual("Device/{deviceId}", get.Template);

            var filter = (ServiceFilterAttribute)Attribute.GetCustomAttribute(method, typeof(ServiceFilterAttribute));
            Assert.AreEqual(typeof(ApiAuthorizationFilter), filter.ServiceType);
        }

        private static ScriptResultsController CreateController()
        {
            return new ScriptResultsController(new Mock<IDataService>().Object, new Mock<IEmailSenderEx>().Object);
        }

        private static ScriptResultsController CreateController(IDataService dataService, string organizationId)
        {
            var httpContext = new DefaultHttpContext();
            httpContext.Request.Headers["OrganizationID"] = organizationId;

            return new ScriptResultsController(dataService, new Mock<IEmailSenderEx>().Object)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext }
            };
        }
    }
}
