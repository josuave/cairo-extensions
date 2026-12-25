using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading.Tasks;

namespace CairoDesktop.NowPlaying
{
    /// <summary>
    /// The parts of Windows.Media.Control (Windows 10 1809+) we need, declared by hand.
    /// The usual projection (Microsoft.Windows.SDK.NET.dll) is a large DLL Cairo doesn't ship, and an extension has to be one DLL.
    /// </summary>
    /// <remarks>
    /// .NET 5+ can't marshal IInspectable or HSTRING, so every interface is IUnknown-based with IInspectable's three methods as
    /// placeholders, and strings are passed as raw handles. Method order is the vtable order from Windows.Foundation.UniversalApiContract.winmd:
    /// don't reorder or remove members, unused ones hold their slot.
    /// The GUIDs of generic interfaces (async operations, event handlers) are derived from their type arguments, as WinRT specifies.
    /// </remarks>
    internal static class MediaInterop
    {
        private const string ManagerClass = "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager";
        private const int MaxThumbnailBytes = 10 * 1024 * 1024;
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        public static async Task<ISessionManager> RequestManagerAsync()
        {
            Marshal.ThrowExceptionForHR(WindowsCreateString(ManagerClass, ManagerClass.Length, out IntPtr name));
            ISessionManagerStatics statics;
            try
            {
                Guid iid = typeof(ISessionManagerStatics).GUID;
                Marshal.ThrowExceptionForHR(RoGetActivationFactory(name, ref iid, out object factory));
                statics = (ISessionManagerStatics)factory;
            }
            finally { WindowsDeleteString(name); }

            var op = (IAsyncOperationManager)statics.RequestAsync();
            await Completed(op).ConfigureAwait(false);
            return op.GetResults();
        }

        public static async Task<IMediaProperties> GetPropertiesAsync(ISession session)
        {
            var op = (IAsyncOperationProperties)session.TryGetMediaPropertiesAsync();
            await Completed(op).ConfigureAwait(false);
            return op.GetResults();
        }

        /// <summary>Waits for a command such as TrySkipNextAsync; false when the player refused it.</summary>
        public static async Task<bool> RunAsync(object operation)
        {
            var op = (IAsyncOperationBoolean)operation;
            await Completed(op).ConfigureAwait(false);
            return op.GetResults() != 0;
        }

        /// <summary>The encoded image (PNG, JPEG...), or null.</summary>
        public static async Task<byte[]> ReadThumbnailAsync(IMediaProperties properties)
        {
            IStreamReference reference = properties.GetThumbnail();
            if (reference == null) return null;
            var op = (IAsyncOperationStream)reference.OpenReadAsync();
            await Completed(op).ConfigureAwait(false);
            object source = op.GetResults();
            if (source == null) return null;

            Guid iid = typeof(IStream).GUID;
            Marshal.ThrowExceptionForHR(CreateStreamOverRandomAccessStream(source, ref iid, out IStream stream));
            IntPtr read = Marshal.AllocCoTaskMem(sizeof(int));
            try
            {
                var buffer = new byte[64 * 1024];
                using (var bytes = new MemoryStream())
                {
                    while (true)
                    {
                        stream.Read(buffer, buffer.Length, read);
                        int count = Marshal.ReadInt32(read);
                        if (count <= 0) break;
                        bytes.Write(buffer, 0, count);
                        if (bytes.Length > MaxThumbnailBytes) return null;
                    }
                    return bytes.Length == 0 ? null : bytes.ToArray();
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(read);
                Marshal.ReleaseComObject(stream);
            }
        }

        /// <summary>Reads and frees a string returned by one of the interfaces below.</summary>
        public static string TakeString(IntPtr hstring)
        {
            if (hstring == IntPtr.Zero) return ""; // WinRT's empty string
            try
            {
                IntPtr chars = WindowsGetStringRawBuffer(hstring, out uint length);
                return Marshal.PtrToStringUni(chars, (int)length);
            }
            finally { WindowsDeleteString(hstring); }
        }

        /// <summary>These read and release an IReference returned by <see cref="IPlaybackInfo"/>; null when there is none.</summary>
        public static bool? TakeBoolean(IntPtr reference) =>
            TakeReference<GetByte, bool>(reference, (GetByte get, out bool value) => { int hr = get(reference, out byte b); value = b != 0; return hr; });

        public static double? TakeDouble(IntPtr reference) =>
            TakeReference<GetDouble, double>(reference, (GetDouble get, out double value) => get(reference, out value));

        public static RepeatMode? TakeRepeatMode(IntPtr reference) =>
            TakeReference<GetInt, RepeatMode>(reference, (GetInt get, out RepeatMode value) => { int hr = get(reference, out int i); value = (RepeatMode)i; return hr; });

        private static T? TakeReference<TGetter, T>(IntPtr reference, Read<TGetter, T> read) where T : struct
        {
            if (reference == IntPtr.Zero) return null;
            try
            {
                // get_Value follows the three methods each of IUnknown and IInspectable.
                IntPtr getValue = Marshal.ReadIntPtr(Marshal.ReadIntPtr(reference), 6 * IntPtr.Size);
                Marshal.ThrowExceptionForHR(read(Marshal.GetDelegateForFunctionPointer<TGetter>(getValue), out T value));
                return value;
            }
            finally { Marshal.Release(reference); }
        }

        private delegate int Read<TGetter, T>(TGetter getter, out T value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetByte(IntPtr self, out byte value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetDouble(IntPtr self, out double value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetInt(IntPtr self, out int value);

        private static async Task Completed(object operation)
        {
            var info = (IAsyncInfo)operation;
            DateTime deadline = DateTime.UtcNow + Timeout;
            while (true)
            {
                switch (info.GetStatus())
                {
                    case AsyncStatus.Completed: return;
                    case AsyncStatus.Canceled: throw new OperationCanceledException();
                    case AsyncStatus.Error:
                        Marshal.ThrowExceptionForHR(info.GetErrorCode());
                        throw new COMException("The media operation failed.");
                }
                if (DateTime.UtcNow > deadline)
                {
                    info.Cancel();
                    throw new TimeoutException("The media player did not answer.");
                }
                await Task.Delay(10).ConfigureAwait(false);
            }
        }

        [DllImport("combase.dll", CharSet = CharSet.Unicode)]
        private static extern int WindowsCreateString(string source, int length, out IntPtr hstring);

        [DllImport("combase.dll")]
        private static extern int WindowsDeleteString(IntPtr hstring);

        [DllImport("combase.dll")]
        private static extern IntPtr WindowsGetStringRawBuffer(IntPtr hstring, out uint length);

        [DllImport("combase.dll")]
        private static extern int RoGetActivationFactory(IntPtr classId, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object factory);

        [DllImport("shcore.dll")]
        private static extern int CreateStreamOverRandomAccessStream([MarshalAs(UnmanagedType.IUnknown)] object source, ref Guid iid, out IStream stream);
    }

    internal enum AsyncStatus { Started, Completed, Canceled, Error }

    internal enum PlaybackStatus { Closed, Opened, Changing, Stopped, Playing, Paused }

    /// <summary>MediaPlaybackAutoRepeatMode.</summary>
    internal enum RepeatMode { None, Track, List }

    /// <summary>EventRegistrationToken.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct EventToken { public long Value; }

    [ComImport, Guid("00000036-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAsyncInfo
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        uint GetId();
        AsyncStatus GetStatus();
        int GetErrorCode();
        void Cancel();
        void Close();
    }

    // IAsyncOperation<GlobalSystemMediaTransportControlsSessionManager>
    [ComImport, Guid("3EEC115E-7346-5C27-8C5F-DA78514A277B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAsyncOperationManager
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        void PutCompleted(IntPtr handler);
        IntPtr GetCompleted();
        ISessionManager GetResults();
    }

    // IAsyncOperation<GlobalSystemMediaTransportControlsSessionMediaProperties>
    [ComImport, Guid("B185E6F3-E0D8-51CB-913F-C98D48C93C46"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAsyncOperationProperties
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        void PutCompleted(IntPtr handler);
        IntPtr GetCompleted();
        IMediaProperties GetResults();
    }

    // IAsyncOperation<IRandomAccessStreamWithContentType>
    [ComImport, Guid("C4A57C5E-32B0-55B3-AD13-CE1C23041ED6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAsyncOperationStream
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        void PutCompleted(IntPtr handler);
        IntPtr GetCompleted();
        [return: MarshalAs(UnmanagedType.IUnknown)] object GetResults();
    }

    // IAsyncOperation<bool>
    [ComImport, Guid("CDB5EFB3-5788-509D-9BE1-71CCB8A3362A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAsyncOperationBoolean
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        void PutCompleted(IntPtr handler);
        IntPtr GetCompleted();
        byte GetResults();
    }

    [ComImport, Guid("2050C4EE-11A0-57DE-AED7-C97C70338245"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ISessionManagerStatics
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        [return: MarshalAs(UnmanagedType.IUnknown)] object RequestAsync();
    }

    [ComImport, Guid("CACE8EAC-E86E-504A-AB31-5FF8FF1BCE49"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ISessionManager
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        ISession GetCurrentSession(); // null when nothing offers media controls
        ISessionList GetSessions();
        EventToken AddCurrentSessionChanged(ICurrentSessionChangedHandler handler);
        void RemoveCurrentSessionChanged(EventToken token);
        EventToken AddSessionsChanged(ISessionsChangedHandler handler);
        void RemoveSessionsChanged(EventToken token);
    }

    [ComImport, Guid("7148C835-9B14-5AE2-AB85-DC9B1C14E1A8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ISession
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        IntPtr GetSourceAppUserModelId();
        [return: MarshalAs(UnmanagedType.IUnknown)] object TryGetMediaPropertiesAsync();
        ITimelineProperties GetTimelineProperties();
        IPlaybackInfo GetPlaybackInfo();
        [return: MarshalAs(UnmanagedType.IUnknown)] object TryPlayAsync();
        [return: MarshalAs(UnmanagedType.IUnknown)] object TryPauseAsync();
        void TryStopAsync();
        void TryRecordAsync();
        void TryFastForwardAsync();
        void TryRewindAsync();
        [return: MarshalAs(UnmanagedType.IUnknown)] object TrySkipNextAsync();
        [return: MarshalAs(UnmanagedType.IUnknown)] object TrySkipPreviousAsync();
        void TryChangeChannelUpAsync();
        void TryChangeChannelDownAsync();
        [return: MarshalAs(UnmanagedType.IUnknown)] object TryTogglePlayPauseAsync();
        [return: MarshalAs(UnmanagedType.IUnknown)] object TryChangeAutoRepeatModeAsync(RepeatMode mode);
        [return: MarshalAs(UnmanagedType.IUnknown)] object TryChangePlaybackRateAsync(double rate);
        [return: MarshalAs(UnmanagedType.IUnknown)] object TryChangeShuffleActiveAsync(byte active);
        [return: MarshalAs(UnmanagedType.IUnknown)] object TryChangePlaybackPositionAsync(long ticks);
        EventToken AddTimelinePropertiesChanged(ITimelineChangedHandler handler);
        void RemoveTimelinePropertiesChanged(EventToken token);
        EventToken AddPlaybackInfoChanged(IPlaybackInfoChangedHandler handler);
        void RemovePlaybackInfoChanged(EventToken token);
        EventToken AddMediaPropertiesChanged(IMediaPropertiesChangedHandler handler);
        void RemoveMediaPropertiesChanged(EventToken token);
    }

    [ComImport, Guid("68856CF6-ADB4-54B2-AC16-05837907ACB6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMediaProperties
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        IntPtr GetTitle();
        IntPtr GetSubtitle();
        IntPtr GetAlbumArtist();
        IntPtr GetArtist();
        IntPtr GetAlbumTitle();
        int GetTrackNumber();
        IntPtr GetGenres();
        int GetAlbumTrackCount();
        IntPtr GetPlaybackType();
        IStreamReference GetThumbnail();
    }

    [ComImport, Guid("94B4B6CF-E8BA-51AD-87A7-C10ADE106127"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPlaybackInfo
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        IPlaybackControls GetControls();
        PlaybackStatus GetPlaybackStatus();
        IntPtr GetPlaybackType();
        // IReference<T>, or zero when the player doesn't say. Raw pointers for MediaInterop.Take*, because .NET Framework
        // turns an IReference<T> into a plain boxed value by itself, and .NET 5+ doesn't.
        IntPtr GetAutoRepeatMode();
        IntPtr GetPlaybackRate();
        IntPtr IsShuffleActive();
    }

    /// <summary>Times are TimeSpan ticks; the last one is a FILETIME.</summary>
    [ComImport, Guid("EDE34136-6F25-588D-8ECF-EA5B6735AAA5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ITimelineProperties
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        long GetStartTime();
        long GetEndTime();
        long GetMinSeekTime();
        long GetMaxSeekTime();
        long GetPosition();
        long GetLastUpdatedTime();
    }

    // IVectorView<GlobalSystemMediaTransportControlsSession>
    [ComImport, Guid("9B2672DA-5088-5A1D-ACD9-A3FC5EF1CFA4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ISessionList
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        ISession GetAt(uint index);
        uint GetSize();
    }

    /// <summary>WinRT booleans are one byte.</summary>
    [ComImport, Guid("6501A3E6-BC7A-503A-BB1B-68F158F3FB03"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPlaybackControls
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        byte IsPlayEnabled();
        byte IsPauseEnabled();
        byte IsStopEnabled();
        byte IsRecordEnabled();
        byte IsFastForwardEnabled();
        byte IsRewindEnabled();
        byte IsNextEnabled();
        byte IsPreviousEnabled();
        byte IsChannelUpEnabled();
        byte IsChannelDownEnabled();
        byte IsPlayPauseToggleEnabled();
        byte IsShuffleEnabled();
        byte IsRepeatEnabled();
        byte IsPlaybackRateEnabled();
        byte IsPlaybackPositionEnabled();
    }

    [ComImport, Guid("33EE3134-1DD6-4E3A-8067-D1C162E8642B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IStreamReference
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        [return: MarshalAs(UnmanagedType.IUnknown)] object OpenReadAsync();
    }

    // WinRT delegates are plain IUnknown interfaces with one method (no IInspectable).

    // TypedEventHandler<GlobalSystemMediaTransportControlsSessionManager, CurrentSessionChangedEventArgs>
    [ComVisible(true), Guid("228BD0ED-1FA2-5E9B-A6EC-42566173103B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ICurrentSessionChangedHandler { void Invoke(IntPtr sender, IntPtr args); }

    // TypedEventHandler<GlobalSystemMediaTransportControlsSessionManager, SessionsChangedEventArgs>
    [ComVisible(true), Guid("2E2A8630-DC8C-530A-9746-BC984D4B029E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISessionsChangedHandler { void Invoke(IntPtr sender, IntPtr args); }

    // TypedEventHandler<GlobalSystemMediaTransportControlsSession, TimelinePropertiesChangedEventArgs>
    [ComVisible(true), Guid("E8BF62AF-FAC1-5FFF-9053-0BF191AE777E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ITimelineChangedHandler { void Invoke(IntPtr sender, IntPtr args); }

    // TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs>
    [ComVisible(true), Guid("2BDF1426-D41F-5896-897F-EFC0B0FA7392"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPlaybackInfoChangedHandler { void Invoke(IntPtr sender, IntPtr args); }

    // TypedEventHandler<GlobalSystemMediaTransportControlsSession, MediaPropertiesChangedEventArgs>
    [ComVisible(true), Guid("0F2CE2B7-AFA7-5ED0-8CB6-8C40CF9B3A5F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMediaPropertiesChangedHandler { void Invoke(IntPtr sender, IntPtr args); }

    /// <summary>Turns any of the media events into a plain callback, on whatever thread Windows raises it.</summary>
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class MediaEventHandler : ICurrentSessionChangedHandler, ISessionsChangedHandler,
        ITimelineChangedHandler, IPlaybackInfoChangedHandler, IMediaPropertiesChangedHandler
    {
        private readonly Action _callback;
        public MediaEventHandler(Action callback) => _callback = callback;
        void ICurrentSessionChangedHandler.Invoke(IntPtr sender, IntPtr args) => _callback();
        void ISessionsChangedHandler.Invoke(IntPtr sender, IntPtr args) => _callback();
        void ITimelineChangedHandler.Invoke(IntPtr sender, IntPtr args) => _callback();
        void IPlaybackInfoChangedHandler.Invoke(IntPtr sender, IntPtr args) => _callback();
        void IMediaPropertiesChangedHandler.Invoke(IntPtr sender, IntPtr args) => _callback();
    }
}
