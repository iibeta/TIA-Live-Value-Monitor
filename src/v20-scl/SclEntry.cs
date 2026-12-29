namespace TiaStMonitor.V20
{
    /// <summary>
    /// SCL-only injection entry. Kept separate from the STL entry so both DLLs
    /// can be started, stopped and rolled back independently.
    /// </summary>
    public static class SclEntry
    {
        public static int Entry(string arg) { return EditorInline.Entry(arg); }
        public static int Rollback(string arg) { return EditorInline.Rollback(arg); }
    }
}
