using System;
using System.Runtime.InteropServices;

namespace RandomWall
{
    internal static class FolderPicker
    {
        private const uint NoChangeDir = 0x8, PickFolders = 0x20, ForceFileSystem = 0x40, PathMustExist = 0x800;
        private const uint FileSystemPath = 0x80058000; // SIGDN_FILESYSPATH
        private const int Cancelled = unchecked((int)0x800704C7);

        public static string Choose(IntPtr owner, string initialFolder)
        {
            var dialog = (IFileDialog)new FileOpenDialog();
            IShellItem selected = null;
            try
            {
                uint options;
                dialog.GetOptions(out options);
                dialog.SetOptions(options | PickFolders | ForceFileSystem | PathMustExist | NoChangeDir);
                dialog.SetTitle("Выберите папку с изображениями");
                dialog.SetOkButtonLabel("Выбрать папку");
                SetInitialFolder(dialog, initialFolder);

                int result = dialog.Show(owner);
                if (result == Cancelled) return null;
                Marshal.ThrowExceptionForHR(result);
                dialog.GetResult(out selected);
                string path;
                selected.GetDisplayName(FileSystemPath, out path);
                return path;
            }
            finally
            {
                if (selected != null) Marshal.ReleaseComObject(selected);
                Marshal.ReleaseComObject(dialog);
            }
        }

        private static void SetInitialFolder(IFileDialog dialog, string path)
        {
            if (!System.IO.Directory.Exists(path)) return;
            Guid iid = typeof(IShellItem).GUID;
            IShellItem folder;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out folder) < 0) return;
            try { dialog.SetFolder(folder); }
            catch (COMException) { } // Если папка недоступна, Windows выберет начальную папку.
            finally { Marshal.ReleaseComObject(folder); }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context,
            ref Guid iid, out IShellItem item);

        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        private class FileOpenDialog { }

        // Порядок методов соответствует таблицам COM из ShObjIdl_core.h.
        [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint count, IntPtr filters);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem folder);
            void SetFolder(IShellItem folder);
            void GetFolder(out IShellItem folder);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem item);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint format, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }
    }
}
