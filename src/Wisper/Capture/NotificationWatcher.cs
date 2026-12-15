using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;
using Wisper.Data;
using Wisper.Infrastructure;
using Wisper.Models;

namespace Wisper.Capture;

/// <summary>
/// Reads the popups Windows lists in its notification center, every 1.5 seconds, and saves each new one.
/// Same method as the PowerShell capture test that passed. Reads only what the popup showed.
/// </summary>
public sealed class NotificationWatcher
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1.5);

    private readonly NoticeStore _store;
    private readonly string _pc;
    private readonly HashSet<string> _seen = new();
    private CancellationTokenSource? _stop;

    public NotificationWatcher(NoticeStore store, string pc)
    {
        _store = store;
        _pc = pc;
    }

    private readonly HashSet<string> _iconTried = new();

    /// <summary>Raised on the capture thread for every notification saved for the first time.</summary>
    public event Action<Notice>? NoticeCaught;

    /// <summary>Raised on the capture thread when an app's icon colour has been read (app key, colour).</summary>
    public event Action<string, System.Windows.Media.Color>? AppColourFound;

    public bool IsRunning => _stop is not null;

    /// <summary>Asks Windows for notification access. Call from the window's thread.</summary>
    public static async Task<UserNotificationListenerAccessStatus> EnsureAccessAsync()
    {
        try
        {
            var listener = UserNotificationListener.Current;
            var status = listener.GetAccessStatus();
            if (status == UserNotificationListenerAccessStatus.Unspecified)
                status = await listener.RequestAccessAsync();
            Log.Info("notification access: " + status);
            return status;
        }
        catch (Exception ex)
        {
            Log.Error("ask for notification access", ex);
            return UserNotificationListenerAccessStatus.Denied;
        }
    }

    public void Start()
    {
        if (_stop is not null) return;
        _stop = new CancellationTokenSource();
        var token = _stop.Token;
        _ = Task.Run(() => RunAsync(token));
        Log.Info("capture started");
    }

    public void Stop()
    {
        _stop?.Cancel();
        _stop = null;
    }

    private async Task RunAsync(CancellationToken token)
    {
        var firstPass = true;
        using var timer = new PeriodicTimer(Every);
        try
        {
            do
            {
                try
                {
                    await PollAsync(firstPass);
                    firstPass = false;
                }
                catch (Exception ex)
                {
                    Log.Error("read the notification list", ex);
                }
            }
            while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException)
        {
        }
        Log.Info("capture stopped");
    }

    private async Task PollAsync(bool firstPass)
    {
        var list = await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast);
        var current = new HashSet<string>();

        foreach (var item in list)
        {
            try
            {
                var key = item.Id + "|" + item.CreationTime.UtcTicks;
                current.Add(key);
                if (!_seen.Add(key)) continue;

                var notice = Build(item, firstPass);
                if (_store.TryInsert(notice))
                    NoticeCaught?.Invoke(notice);

                // An app Wisper has no colour for yet: read its icon once per run.
                var appKey = notice.AppKey;
                if (AppThemes.NeedsIcon(notice.AppName, notice.AppId, appKey) && _iconTried.Add(appKey))
                {
                    var colour = await IconColour.FromAsync(item);
                    if (colour is { } c) AppColourFound?.Invoke(appKey, c);
                }
            }
            catch (Exception ex)
            {
                // One bad notification must never stop the rest (lesson from capture test v1 and v2).
                Log.Error("handle one notification", ex);
            }
        }

        // Keep memory small: forget what Windows no longer lists.
        _seen.IntersectWith(current);
    }

    private Notice Build(UserNotification item, bool firstPass)
    {
        string? appName = null, appId = null;
        DateTimeOffset? created = null;
        var lines = new List<string>();
        var problems = new List<string>();

        try { appName = item.AppInfo?.DisplayInfo?.DisplayName; } catch (Exception ex) { problems.Add("app name: " + ex.Message); }
        try { appId = item.AppInfo?.AppUserModelId; } catch (Exception ex) { problems.Add("app id: " + ex.Message); }
        try { created = item.CreationTime; } catch (Exception ex) { problems.Add("time: " + ex.Message); }
        try
        {
            var binding = item.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
            if (binding is null)
            {
                problems.Add("no standard text block");
            }
            else
            {
                foreach (var t in binding.GetTextElements())
                {
                    var text = Notice.Clean(t.Text ?? "");
                    if (text.Length > 0) lines.Add(text);
                }
            }
        }
        catch (Exception ex)
        {
            problems.Add("text: " + ex.Message);
        }

        return new Notice
        {
            Id = Guid.NewGuid().ToString("N"),
            Pc = _pc,
            WindowsId = item.Id,
            AppName = string.IsNullOrWhiteSpace(appName) ? null : appName,
            AppId = string.IsNullOrWhiteSpace(appId) ? null : appId,
            Created = created,
            Caught = DateTimeOffset.Now,
            Lines = lines,
            WasAlreadyThere = firstPass,
            Problems = problems.Count > 0 ? string.Join("; ", problems) : null,
            State = NoticeState.New,
        };
    }
}
