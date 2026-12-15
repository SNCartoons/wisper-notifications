using System;
using System.Collections.Generic;
using Wisper.Data;
using Wisper.Models;

namespace Wisper.Infrastructure;

/// <summary>
/// Made-up notifications for demo mode (<c>Wisper.exe --demo</c>) and the README screenshot.
/// Every name, channel and message here is invented.
/// </summary>
public static class DemoData
{
    /// <summary>The notification demo mode opens in the detail panel.</summary>
    public const string SelectedId = "demo-read-1";

    public static void Seed(NoticeStore store)
    {
        var now = DateTimeOffset.Now;
        uint windowsId = 5000;

        void Add(string id, string app, string appId, int minutesAgo, NoticeState state, bool pinned, params string[] lines)
        {
            var when = now.AddMinutes(-minutesAgo);
            store.TryInsert(new Notice
            {
                Id = id,
                Pc = "DEMO-PC",
                WindowsId = windowsId++,
                AppName = app.Length == 0 ? null : app,
                AppId = appId.Length == 0 ? null : appId,
                Created = when,
                Caught = when.AddSeconds(1),
                Lines = lines,
                State = state,
                Pinned = pinned,
            });
        }

        const string discord = "com.squirrel.Discord.Discord";
        const string slack = "com.squirrel.slack.slack";
        const string outlook = "Microsoft.OutlookForWindows";
        const string steam = "Valve.Steam.Client";
        const string claude = "Claude.Desktop";
        const string chatgpt = "OpenAI.ChatGPT.Desktop";

        // New
        Add("demo-new-1", "Discord", discord, 3, NoticeState.New, false, "Mara (#vfx-shots, Kettle Studio)", "Shot 0420 comp is up for review. Can you look before dailies?");
        Add("demo-new-2", "Slack", slack, 6, NoticeState.New, false, "Priya Raman", "Render farm is back up. Requeue anything that failed after 11.");
        Add("demo-new-3", "Discord", discord, 9, NoticeState.New, false, "Jonas", "You around? Quick question about the sim cache.");
        for (var i = 0; i < 5; i++)
            Add("demo-repeat-" + i, "Claude", claude, 12 + i * 7, NoticeState.New, false, "Claude", "Your answer is ready to read");
        Add("demo-new-4", "Outlook", outlook, 15, NoticeState.New, false, "Dailies in 15 minutes", "Screening Room B, 1:30 PM to 2:15 PM");
        Add("demo-new-5", "Slack", slack, 24, NoticeState.New, false, "Sam Okafor", "Approved, with one note on the edge blur.");
        Add("demo-new-6", "Steam", steam, 51, NoticeState.New, false, "Download complete", "An update finished installing.");

        // Read
        Add(SelectedId, "Discord", discord, 72, NoticeState.Read, true, "Tabletop Night (#rules-questions, Saturday Dice)", "Does cover stack with the high ground bonus?");
        Add("demo-read-2", "Slack", slack, 96, NoticeState.Read, false, "Dev Patel", "Lunch order goes in at 12:30. Add yours to the thread.");
        Add("demo-read-3", "ChatGPT", chatgpt, 125, NoticeState.Read, false, "Weekend trip ideas", "Here are three easy day trips within two hours of the city.");

        // Archive
        Add("demo-arch-1", "Outlook", outlook, 60 * 22, NoticeState.Archived, false, "Weekly schedule sent", "The updated shot schedule is attached.");
        Add("demo-arch-2", "Discord", discord, 60 * 23, NoticeState.Archived, false, "Mara (#vfx-shots, Kettle Studio)", "Morning. Plates for 0420 are on the server.");
        Add("demo-arch-3", "", "", 60 * 30, NoticeState.Archived, false, "Reminder", "Stretch break");
    }
}
