using System;
using System.Diagnostics;

namespace WinTool.UI
{
    sealed class MediaArtwork
    {
        byte[] appIcon;
        int iconPid;

        public byte[] AppIcon(int pid)
        {
            if (pid == iconPid)
                return appIcon;
            iconPid = pid;
            appIcon = null;
            if (pid > 0)
                try
                {
                    using (var p = Process.GetProcessById(pid))
                    using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(p.MainModule.FileName))
                    using (var bmp = icon.ToBitmap())
                    using (var buffer = new System.IO.MemoryStream())
                    {
                        bmp.Save(buffer, System.Drawing.Imaging.ImageFormat.Png);
                        appIcon = buffer.ToArray();
                    }
                }
                catch (Exception) { }
            return appIcon;
        }
    }
}
