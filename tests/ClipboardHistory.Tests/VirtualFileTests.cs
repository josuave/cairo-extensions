using CairoDesktop.ClipboardHistory;
using System;
using System.Linq;
using System.Text;
using Xunit;

public class VirtualFileTests
{
    [Fact]
    public void Image_name_is_a_valid_file_name_that_sorts_by_time()
    {
        string name = VirtualFile.ImageName(new DateTime(2026, 3, 4, 5, 6, 7));
        Assert.Equal("Clipboard 2026-03-04 050607.png", name);
        Assert.Equal(-1, name.IndexOfAny("\\/:*?\"<>|".ToCharArray()));
    }

    /// <summary>Offsets from FILEGROUPDESCRIPTORW and FILEDESCRIPTORW in shlobj_core.h.</summary>
    [Fact]
    public void Descriptor_has_the_layout_Windows_reads()
    {
        byte[] d = VirtualFile.Descriptor("a é.png", 0x1_0000_0002);
        Assert.Equal(4 + 592, d.Length);
        Assert.Equal(1u, BitConverter.ToUInt32(d, 0));
        Assert.Equal(0x80004044u, BitConverter.ToUInt32(d, 4));
        Assert.Equal(0x80u, BitConverter.ToUInt32(d, 40));
        Assert.Equal(1u, BitConverter.ToUInt32(d, 68));
        Assert.Equal(2u, BitConverter.ToUInt32(d, 72));
        Assert.Equal("a é.png", Encoding.Unicode.GetString(d, 76, 520).TrimEnd('\0'));
        Assert.All(d.Skip(8).Take(32), b => Assert.Equal(0, b));
    }

    [Fact]
    public void Descriptor_rejects_names_that_do_not_fit()
    {
        Assert.Equal(596, VirtualFile.Descriptor(new string('a', 259), 1).Length);
        Assert.Throws<ArgumentException>(() => VirtualFile.Descriptor(new string('a', 260), 1));
        Assert.Throws<ArgumentException>(() => VirtualFile.Descriptor("", 1));
    }
}
