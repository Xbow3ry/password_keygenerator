using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

static class WindowsHello {
    static readonly Guid Interop = new Guid("39e050c3-4e74-441a-8dc0-b81104df949c");
    static readonly Guid VerificationOperation = new Guid("fd596ffd-2318-558f-9dbe-d21df43764a5");
    static readonly Guid AsyncInfo = new Guid("00000036-0000-0000-c000-000000000046");

    [DllImport("combase.dll")] static extern int RoInitialize(uint kind);
    [DllImport("combase.dll")] static extern void RoUninitialize();
    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    static extern int WindowsCreateString(string source, uint length, out IntPtr value);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr value);
    [DllImport("combase.dll")]
    static extern int RoGetActivationFactory(IntPtr name, ref Guid iid, out IntPtr factory);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int Request(IntPtr self, IntPtr owner, IntPtr message, ref Guid iid, out IntPtr operation);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int ReadInt(IntPtr self, out int value);

    static T Method<T>(IntPtr obj, int slot) where T : class {
        IntPtr vtable = Marshal.ReadIntPtr(obj);
        IntPtr method = Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer(method, typeof(T)) as T;
    }

    static void Check(int result) { Marshal.ThrowExceptionForHR(result); }

    static IntPtr HString(string value) {
        IntPtr handle;
        Check(WindowsCreateString(value, (uint)value.Length, out handle));
        return handle;
    }

    public static async Task<bool> Verify(IntPtr owner) {
        IntPtr name = IntPtr.Zero, message = IntPtr.Zero, factory = IntPtr.Zero;
        IntPtr operation = IntPtr.Zero, info = IntPtr.Zero;
        Check(RoInitialize(0));
        try {
            name = HString("Windows.Security.Credentials.UI.UserConsentVerifier");
            message = HString("Подтвердите вход, чтобы открыть хранилище приложения «Ключ».");
            var interopId = Interop;
            Check(RoGetActivationFactory(name, ref interopId, out factory));
            var resultId = VerificationOperation;
            Check(Method<Request>(factory, 6)(factory, owner, message, ref resultId, out operation));
            var infoId = AsyncInfo;
            Check(Marshal.QueryInterface(operation, ref infoId, out info));
            var status = Method<ReadInt>(info, 7);
            int state;
            do {
                Check(status(info, out state));
                if (state == 0) await Task.Delay(150);
            } while (state == 0);
            if (state != 1) return false;

            int verified;
            Check(Method<ReadInt>(operation, 8)(operation, out verified));
            return verified == 0;
        } finally {
            if (info != IntPtr.Zero) Marshal.Release(info);
            if (operation != IntPtr.Zero) Marshal.Release(operation);
            if (factory != IntPtr.Zero) Marshal.Release(factory);
            if (message != IntPtr.Zero) WindowsDeleteString(message);
            if (name != IntPtr.Zero) WindowsDeleteString(name);
            RoUninitialize();
        }
    }
}
