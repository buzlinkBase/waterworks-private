using Microsoft.AspNetCore.Mvc;
using WaterWorks.Core.Notifications;

namespace WaterWorks.Api.Controllers;

/// <summary>The bell in the header. Everyone signed in has their own, so no permission is asked.</summary>
[Route("api/v1/notifications")]
[ApiController]
public class NotificationsController(INotificationService notifications) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<NotificationList>> Get(CancellationToken token) => Ok(await notifications.GetAsync(token));

    [HttpPost("read")]
    public async Task<ActionResult<NotificationList>> MarkRead(MarkReadRequest request, CancellationToken token) => Ok(await notifications.MarkReadAsync(request, token));
}
