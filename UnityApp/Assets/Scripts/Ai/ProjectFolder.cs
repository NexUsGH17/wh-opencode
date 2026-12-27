using System;
using System.Runtime.InteropServices;
using System.Text;

namespace WhaleFocus.Ai
{
    internal static class ProjectFolder
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Info
        {
            public IntPtr owner,root,display;
            public string title;
            public uint flags;
            public IntPtr callback,data;
            public int icon;
        }
        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SHBrowseForFolderW(ref Info info);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern bool SHGetPathFromIDListW(IntPtr id,StringBuilder path);
#endif
        internal static string Pick()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            var info=new Info{owner=GetActiveWindow(),display=Marshal.AllocCoTaskMem(2048),title="选择允许 Agent 访问的项目文件夹",flags=0x0011};
            IntPtr pid=IntPtr.Zero;
            try{
                pid=SHBrowseForFolderW(ref info);
                if(pid==IntPtr.Zero)return null;
                var path=new StringBuilder(1024);
                if(SHGetPathFromIDListW(pid,path))return path.ToString();
            }
            finally{
                if(pid!=IntPtr.Zero)Marshal.FreeCoTaskMem(pid);
                Marshal.FreeCoTaskMem(info.display);
            }
#endif
            return null;
        }
    }
}
