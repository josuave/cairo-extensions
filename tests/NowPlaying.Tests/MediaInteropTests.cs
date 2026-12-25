using CairoDesktop.NowPlaying;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace NowPlaying.Tests
{
    /// <summary>A wrong GUID only fails at run time on Windows, so derive the generic ones again here from the types they stand for.</summary>
    public class MediaInteropTests
    {
        private const string Session = "GlobalSystemMediaTransportControlsSession";

        [Fact]
        public void Async_operation_guids_match_their_type_arguments()
        {
            Assert.Equal(Operation("b1"), typeof(IAsyncOperationBoolean).GUID);
            Assert.Equal(Operation(Class(Session + "Manager", typeof(ISessionManager).GUID)), typeof(IAsyncOperationManager).GUID);
            Assert.Equal(Operation(Class(Session + "MediaProperties", typeof(IMediaProperties).GUID)), typeof(IAsyncOperationProperties).GUID);
            Assert.Equal(Operation("{cc254827-4b3d-438f-9232-10c76bc7e038}"), typeof(IAsyncOperationStream).GUID);
        }

        [Fact]
        public void Collection_and_nullable_guids_match_their_type_arguments()
        {
            Assert.Equal(Derive($"pinterface({{bbe1fa4c-b0e3-4583-baef-1f1b2e483e56}};{Class(Session, typeof(ISession).GUID)})"), typeof(ISessionList).GUID);
            Assert.Equal(Reference("b1"), typeof(IReferenceBoolean).GUID);
            Assert.Equal(Reference("f8"), typeof(IReferenceDouble).GUID);
            Assert.Equal(Reference("enum(Windows.Media.MediaPlaybackAutoRepeatMode;i4)"), typeof(IReferenceRepeatMode).GUID);
        }

        [Fact]
        public void Event_handler_guids_match_their_type_arguments()
        {
            string manager = Class(Session + "Manager", typeof(ISessionManager).GUID), session = Class(Session, typeof(ISession).GUID);
            Assert.Equal(Handler(manager, Class("CurrentSessionChangedEventArgs", new Guid("6969cb39-0bfa-5fe0-8d73-09cc5e5408e1"))),
                typeof(ICurrentSessionChangedHandler).GUID);
            Assert.Equal(Handler(session, Class("PlaybackInfoChangedEventArgs", new Guid("786756c2-bc0d-50a5-8807-054291fef139"))),
                typeof(IPlaybackInfoChangedHandler).GUID);
            Assert.Equal(Handler(session, Class("MediaPropertiesChangedEventArgs", new Guid("7d3741cb-adf0-5cef-91ba-cfabcdd77678"))),
                typeof(IMediaPropertiesChangedHandler).GUID);
            Assert.Equal(Handler(session, Class("TimelinePropertiesChangedEventArgs", new Guid("29033a2f-c923-5a77-bcaf-055ff415ad32"))),
                typeof(ITimelineChangedHandler).GUID);
            Assert.Equal(Handler(manager, Class("SessionsChangedEventArgs", new Guid("bbf0cd32-42c4-5a58-b317-f34bbfbd26e0"))),
                typeof(ISessionsChangedHandler).GUID);
        }

        private static string Class(string name, Guid iid) => $"rc(Windows.Media.Control.{name};{{{iid}}})";
        private static Guid Operation(string arg) => Derive($"pinterface({{9fc2b0bb-e446-44e2-aa61-9cab8f636af2}};{arg})");
        private static Guid Reference(string arg) => Derive($"pinterface({{61c17706-2d65-11e0-9ae8-d48564015472}};{arg})");
        private static Guid Handler(string sender, string args) => Derive($"pinterface({{9de1c534-6ae1-11e0-84e1-18a905bcc53f}};{sender};{args})");

        /// <summary>WinRT's rule for generic interfaces: a version 5 UUID of the type signature.</summary>
        private static Guid Derive(string signature)
        {
            byte[] ns = new Guid("11f47ad5-7b73-42c0-abae-878b1e16adee").ToByteArray(bigEndian: true);
            byte[] hash = SHA1.HashData(ns.Concat(Encoding.UTF8.GetBytes(signature)).ToArray());
            hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
            hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
            return new Guid(hash.AsSpan(0, 16), bigEndian: true);
        }
    }
}
