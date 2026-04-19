public static unsafe class IntPtrExtensions
{
    public static void* ToPointerOrNull(this IntPtr ptr)
    {
        return ptr == IntPtr.Zero ? null : ptr.ToPointer();
    }

    public static IntPtr Add(this IntPtr p, long a)
    {
        return new IntPtr(p + a);
    }
}