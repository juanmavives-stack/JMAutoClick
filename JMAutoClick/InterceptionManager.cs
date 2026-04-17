using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace JMAutoClick
{
    public class InterceptionManager
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct InterceptionMouseStroke
        {
            public ushort state;
            public ushort flags;
            public short rolling;
            public int x;
            public int y;
            public uint information;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct InterceptionKeyStroke
        {
            public ushort code;
            public ushort state;
            public uint information;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct InterceptionStroke
        {
            [FieldOffset(0)] public InterceptionMouseStroke mouse;
            [FieldOffset(0)] public InterceptionKeyStroke key;
        }

        [DllImport("interception.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr interception_create_context();

        [DllImport("interception.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern void interception_destroy_context(IntPtr context);

        [DllImport("interception.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int interception_send(IntPtr context, int device, ref InterceptionStroke stroke, uint nstroke);

        private IntPtr context = IntPtr.Zero;
        private int mouseId = 11; // Los Mouse en Windows para Interception usualmente son ID 11 o superiores
        private int keyboardId = 1; // El primer teclado de Hardware suele ser el 1

        public InterceptionManager()
        {
            try {
                context = interception_create_context();
            } catch {
                context = IntPtr.Zero; // Si la DLL falta o el driver no está instalado, interceptará silenciosamente
            }
        }

        ~InterceptionManager()
        {
            // if (context != IntPtr.Zero) interception_destroy_context(context); // Causa problemas al destruir el hook a veces
        }

        public bool IsAvailable => context != IntPtr.Zero;

        public void SendClick(bool left, bool isHuman)
        {
            if (context == IntPtr.Zero) return;

            InterceptionStroke stroke = new InterceptionStroke();
            stroke.mouse.state = (ushort)(left ? 0x01 : 0x04); // LeftDown o RightDown
            interception_send(context, mouseId, ref stroke, 1);

            if (isHuman) Thread.Sleep(new Random().Next(15, 45)); // Hold Time

            stroke.mouse.state = (ushort)(left ? 0x02 : 0x08); // LeftUp o RightUp
            interception_send(context, mouseId, ref stroke, 1);
        }

        public void SendKeyStatus(ushort scanCode, bool down)
        {
            if (context == IntPtr.Zero) return;
            InterceptionStroke stroke = new InterceptionStroke();
            stroke.key.code = scanCode;
            stroke.key.state = (ushort)(down ? 0 : 1); 
            interception_send(context, keyboardId, ref stroke, 1);
        }
    }
}
