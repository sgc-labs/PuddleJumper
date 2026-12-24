// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>What a press of Start sharing or Stop sharing sends to the service, answered as the sharing program does (snowflake/host/choice.go, host.go).</summary>
internal sealed partial class FakePc
{
    /// <summary>Windows' answer to the request: 0, or its error number. A Continue that the program does not take is accepted by Windows all the same.</summary>
    public int Send(string service, ServiceRequest request)
    {
        Log.Add("press " + request);
        switch (request)
        {
            case ServiceRequest.Start or ServiceRequest.StartStopped:
                if (ServiceState != "STOPPED") { return 1056; }
                if (request == ServiceRequest.StartStopped) { StopContent ??= []; }
                ServiceState = RefusesItsSettings() ? "STOPPED" : StateOnStart();
                _runsFrom = SnowflakeLayout.ExeName;
                TakeConf();
                return 0;
            case ServiceRequest.Pause:
                if (ServiceState != "RUNNING") { return 1062; }
                StopContent ??= [];
                ServiceState = "PAUSED";
                return 0;
            default:
                if (ServiceState is not ("RUNNING" or "PAUSED")) { return 1062; }
                // the pinned program reads the file at each Continue: one that says the settings were reset, or that cannot be read, holds
                if (ReadsStop && (HeldFile == "stop" || ProxyStop.IsSettingsReset(StopContent))) { return 0; }
                (StopContent, ServiceState) = (null, "RUNNING");
                return 0;
        }
    }
}
