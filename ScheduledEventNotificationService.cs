using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace DemoCompany.Notifications.Background
{
    /// <summary>
    /// A background service that checks for scheduled events every hour
    /// and sends notifications (push/email) to registered users
    /// based on their preferences.
    /// 
    /// Demonstrates:
    /// - Background service architecture
    /// - Scoped DI usage
    /// - Async EF Core queries
    /// - Notification dispatch and logging
    /// </summary>
    public class ScheduledEventNotificationService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<ScheduledEventNotificationService> _logger;
        private readonly INotificationProvider _notificationProvider;
        private readonly IEmailProvider _emailProvider;

        public ScheduledEventNotificationService(
            IServiceScopeFactory scopeFactory,
            INotificationProvider notificationProvider,
            IEmailProvider emailProvider,
            ILogger<ScheduledEventNotificationService> logger)
        {
            _scopeFactory = scopeFactory;
            _notificationProvider = notificationProvider;
            _emailProvider = emailProvider;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogInformation("Notification background service executing at: {time}", DateTime.UtcNow);

                try
                {
                    await ProcessNotificationsAsync(stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error occurred while processing notifications.");
                }

                await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
            }
        }

        private async Task ProcessNotificationsAsync(CancellationToken token)
        {
            using var scope = _scopeFactory.CreateScope();
            var eventRepository = scope.ServiceProvider.GetRequiredService<IEventRepository>();

            var upcomingEvents = await GetUpcomingEventsAsync(eventRepository, token);

            foreach (var group in upcomingEvents)
            {
                var userId = group.Key;
                var events = group.ToList();
                var firstEvent = events.FirstOrDefault();

                if (firstEvent == null) continue;

                var userDevices = firstEvent.User.Devices;
                var preferences = GetNotificationPreferences(firstEvent);

                if (ShouldSendPush(preferences) &&
                    !await NotificationAlreadySentAsync(firstEvent.Id, userId, DeliveryType.Push))
                {
                    await SendPushNotificationsAsync(events, userDevices);
                }

                if (ShouldSendEmail(preferences) &&
                    !await NotificationAlreadySentAsync(firstEvent.Id, userId, DeliveryType.Email))
                {
                    await SendEmailNotificationAsync(firstEvent);
                }
            }
        }

        private async Task<List<IGrouping<int, EventEntity>>> GetUpcomingEventsAsync(IEventRepository repo, CancellationToken token)
        {
            var now = DateTime.UtcNow;
            var end = now.AddHours(24);

            var events = await repo.Query()
                .Include(e => e.User)
                    .ThenInclude(u => u.Devices)
                .Include(e => e.User.NotificationPreferences)
                .Include(e => e.Logs)
                .Where(e => e.StartDate >= now && e.StartDate <= end)
                .ToListAsync(token);

            return events.GroupBy(e => e.UserId).ToList();
        }

        private static List<UserNotificationPreference> GetNotificationPreferences(EventEntity e) =>
            e.User?.NotificationPreferences
                ?.Where(p => p.Category == NotificationCategory.ScheduledEvent)
                .ToList()
            ?? new();

        private static bool ShouldSendPush(List<UserNotificationPreference> prefs) =>
            prefs.Count == 0 || prefs.Any(p => p.Type == DeliveryType.Push && p.Enabled);

        private static bool ShouldSendEmail(List<UserNotificationPreference> prefs) =>
            prefs.Count == 0 || prefs.Any(p => p.Type == DeliveryType.Email && p.Enabled);

        private async Task<bool> NotificationAlreadySentAsync(int eventId, int userId, DeliveryType type)
        {
            using var scope = _scopeFactory.CreateScope();
            var logRepo = scope.ServiceProvider.GetRequiredService<INotificationLogRepository>();

            return await logRepo.Query()
                .AnyAsync(l => l.EventId == eventId &&
                               l.UserId == userId &&
                               l.Type == type &&
                               l.IsSent, CancellationToken.None);
        }

        private async Task SendPushNotificationsAsync(List<EventEntity> events, IEnumerable<UserDevice> devices)
        {
            var first = events.First();
            var payload = new Dictionary<string, string>
            {
                { "eventId", first.Id.ToString() },
                { "message", $"Your event '{first.Title}' starts soon." }
            };

            foreach (var device in devices)
            {
                await _notificationProvider.SendAsync(new NotificationRequest
                {
                    DeviceToken = device.Token,
                    Data = payload,
                    Category = NotificationCategory.ScheduledEvent
                });

                await LogNotificationAsync(first.UserId, first.Id, DeliveryType.Push);
            }
        }

        private async Task SendEmailNotificationAsync(EventEntity e)
        {
            var placeholders = new Dictionary<string, string>
            {
                { "USERNAME", e.User.Name },
                { "DATE", e.StartDate.ToString("MM/dd/yyyy HH:mm") },
                { "TITLE", e.Title },
                { "LOCATION", e.Location ?? "N/A" }
            };

            await _emailProvider.SendAsync(new EmailRequest
            {
                To = e.User.Email,
                Template = "ScheduledEventReminder",
                Parameters = placeholders
            });

            await LogNotificationAsync(e.UserId, e.Id, DeliveryType.Email);
        }

        private async Task LogNotificationAsync(int userId, int eventId, DeliveryType type)
        {
            using var scope = _scopeFactory.CreateScope();
            var logRepo = scope.ServiceProvider.GetRequiredService<INotificationLogRepository>();

            await logRepo.AddAsync(new NotificationLog
            {
                UserId = userId,
                EventId = eventId,
                Type = type,
                IsSent = true,
                Timestamp = DateTime.UtcNow
            });

            await logRepo.SaveChangesAsync();
        }
    }
}
