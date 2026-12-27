using System;
using System.Collections.Generic;

namespace CodeBrix.VideoEncoding.StreamServer.Settings;

/// <summary>Settings of the <c>mediamtx.yml</c> format for something that this server does not do.</summary>
internal sealed class SkippedFeature
{
    private readonly string switchName;
    private readonly HashSet<string> names;

    /// <param name="notice">What the user is told, or null for settings that may be skipped silently.</param>
    /// <param name="switchName">The setting that turns the feature on; while it is off, nobody needs to be told.</param>
    /// <param name="names">All its settings, separated by spaces.</param>
    private SkippedFeature(string notice, string switchName, string names)
    {
        Notice = notice;
        this.switchName = switchName;
        this.names = new HashSet<string>(names.Split(' '), StringComparer.Ordinal);
    }

    public static readonly SkippedFeature[] OfServer =
    [
        new SkippedFeature("There is no log file; messages go to the application. The log settings are skipped.", null,
            "logLevel logDestinations logStructured logFile sysLogPrefix dumpPackets"),
        new SkippedFeature(null, null, "writeQueueSize readBufferCount udpReadBufferSize udpWriteBufferSize rtspUDPReadBufferSize"),
        new SkippedFeature("Commands (runOn...) are not run; the application gets events instead.", null,
            "runOnConnect runOnConnectRestart runOnDisconnect"),
        new SkippedFeature("The web pages (ui) are not available here; their settings are skipped.", "ui",
            "ui uiAddress uiAllStreamsCols uiAllStreamsRows uiHost uiLiveProtocol uiServerCert uiServerKey uiViews"),
        new SkippedFeature("The metrics page is not available here; its settings are skipped. The control API can be asked instead.", "metrics",
            "metrics metricsAddress metricsEncryption metricsServerCert metricsServerKey metricsTrustedProxies metricsAllowOrigin metricsAllowOrigins"),
        new SkippedFeature("Performance reports (pprof) are not available here; their settings are skipped.", "pprof",
            "pprof pprofAddress pprofEncryption pprofServerCert pprofServerKey pprofTrustedProxies pprofAllowOrigin pprofAllowOrigins"),
        new SkippedFeature("Playing recordings is not available here; its settings are skipped.", "playback",
            "playback playbackAddress playbackEncryption playbackServerCert playbackServerKey playbackTrustedProxies playbackAllowOrigin playbackAllowOrigins"),
        new SkippedFeature("Web pages of other sites cannot use the control API here; the allowed origins are skipped.", null, "apiAllowOrigin apiAllowOrigins"),
        new SkippedFeature("RTMP is not available here; its settings are skipped.", "rtmp",
            "rtmp rtmpDisable rtmpEncryption rtmpAddress rtmpsAddress rtmpServerCert rtmpServerKey rtmpTrustedProxies"),
        new SkippedFeature("HLS is not available here; its settings are skipped.", "hls",
            "hls hlsDisable hlsAddress hlsEncryption hlsServerCert hlsServerKey hlsAllowOrigin hlsAllowOrigins hlsTrustedProxies hlsAlwaysRemux hlsVariant " +
            "hlsSegmentCount hlsSegmentDuration hlsPartDuration hlsSegmentMaxSize hlsDirectory hlsMuxerCloseAfter hlsCDNSecret"),
        new SkippedFeature("WebRTC is not available here; its settings are skipped.", "webrtc",
            "webrtc webrtcDisable webrtcAddress webrtcEncryption webrtcServerCert webrtcServerKey webrtcAllowOrigin webrtcAllowOrigins webrtcTrustedProxies " +
            "webrtcLocalUDPAddress webrtcLocalTCPAddress webrtcIPsFromInterfaces webrtcIPsFromInterfacesList webrtcIPsFromInterfacesExcludeList " +
            "webrtcAdditionalHosts webrtcICEServers webrtcICEServers2 webrtcSTUNGatherTimeout webrtcHandshakeTimeout webrtcTrackGatherTimeout " +
            "webrtcICEHostNAT1To1IPs webrtcICEUDPMuxAddress webrtcICETCPMuxAddress"),
        new SkippedFeature("SRT is not available here; its settings are skipped.", "srt", "srt srtAddress srtMinLatency srtLossMaxTTL"),
        new SkippedFeature("MoQ is not available here; its settings are skipped.", "moq",
            "moq moqHTTP2Address moqHTTP3Address moqHTTPS2Address moqHTTPS3Address moqQUICAddress moqServerCert moqServerKey moqAllowOrigins moqTrustedProxies"),
        new SkippedFeature(null, null,
            "multicastIPRange multicastRTPPort multicastRTCPPort multicastSRTPPort multicastSRTCPPort srtpAddress srtcpAddress"),
        new SkippedFeature("Recording is not available here; its settings are skipped.", "record",
            "record recordPath recordFormat recordPartDuration recordSegmentDuration recordDeleteAfter")
    ];

    public static readonly SkippedFeature[] OfPath =
    [
        new SkippedFeature("Recording is not available here; its settings are skipped.", "record",
            "record playback recordPath recordFormat recordPartDuration recordMaxPartSize recordSegmentDuration recordDeleteAfter"),
        new SkippedFeature("A stand-in for a missing stream (alwaysAvailable) is not available here; its settings are skipped.", "alwaysAvailable",
            "alwaysAvailable alwaysAvailableTracks alwaysAvailableFile alwaysAvailableRecorded"),
        new SkippedFeature("Passing a stream on to other servers (forward) is not available here; let the other server fetch it. The setting is skipped.", null,
            "forward"),
        new SkippedFeature("The clock of a source (useAbsoluteTimestamp) is not used here; the setting is skipped.", null, "useAbsoluteTimestamp"),
        new SkippedFeature("Commands (runOn...) are not run; the application gets events instead.", null,
            "runOnInit runOnInitRestart runOnDemand runOnDemandRestart runOnUnDemand runOnAvailable runOnAvailableRestart runOnUnavailable " +
            "runOnReady runOnReadyRestart runOnNotReady runOnOnline runOnOnlineRestart runOnOffline runOnRead runOnReadRestart runOnUnread " +
            "runOnRecordSegmentCreate runOnRecordSegmentComplete"),

        // These belong to kinds of sources that are refused by name in "source", or change nothing without one.
        new SkippedFeature(null, null,
            "name runOnDemandStartTimeout runOnDemandCloseAfter srtReadPassphrase srtPublishPassphrase rtspDemuxMpegts rtspAnyPort sourceAnyPortEnable rtspRangeType rtspRangeStart " +
            "rtspScale rtspUDPReadBufferSize rtspUDPSourcePortRange mpegtsUDPReadBufferSize rtpSDP rtpUDPReadBufferSize moqTransport whepBearerToken " +
            "whepSTUNGatherTimeout whepHandshakeTimeout whepTrackGatherTimeout rpiCameraCamID rpiCameraSecondary rpiCameraWidth rpiCameraHeight " +
            "rpiCameraHFlip rpiCameraVFlip rpiCameraBrightness rpiCameraContrast rpiCameraSaturation rpiCameraSharpness rpiCameraExposure rpiCameraAWB " +
            "rpiCameraAWBGains rpiCameraDenoise rpiCameraShutter rpiCameraMetering rpiCameraGain rpiCameraEV rpiCameraROI rpiCameraHDR rpiCameraTuningFile " +
            "rpiCameraMode rpiCameraFPS rpiCameraAfMode rpiCameraAfRange rpiCameraAfSpeed rpiCameraLensPosition rpiCameraAfWindow rpiCameraFlickerPeriod " +
            "rpiCameraTextOverlayEnable rpiCameraTextOverlay rpiCameraCodec rpiCameraIDRPeriod rpiCameraBitrate rpiCameraProfile rpiCameraLevel " +
            "rpiCameraHardwareH264Profile rpiCameraHardwareH264Level rpiCameraSoftwareH264Profile rpiCameraSoftwareH264Level rpiCameraH264Profile " +
            "rpiCameraH264Level rpiCameraJPEGQuality rpiCameraMJPEGQuality")
    ];

    public string Notice { get; }

    public bool Contains(string name) => names.Contains(name);

    /// <summary>Whether these settings ask for something, so that somebody would miss it.</summary>
    public bool IsWanted(IReadOnlyList<KeyValuePair<string, SettingNode>> members)
    {
        if (Notice == null) return false;
        bool wanted = false;
        foreach (KeyValuePair<string, SettingNode> member in members)
        {
            if (member.Key == switchName) return !member.Value.IsOff;
            wanted |= Contains(member.Key) && !member.Value.IsOff;
        }

        return wanted;
    }
}
