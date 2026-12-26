using System.Threading.Tasks;
using Windows.Foundation;

namespace VectoNotch
{
    /// <summary>
    /// Lets WinRT calls be awaited. The stock helper in System.Runtime.WindowsRuntime needs the
    /// Windows SDK to compile against; this keeps the project buildable on a plain Windows install.
    /// </summary>
    internal static class WinRt
    {
        public static Task<T> Wait<T>(this IAsyncOperation<T> op)
        {
            var t = new TaskCompletionSource<T>();
            op.Completed = delegate(IAsyncOperation<T> o, AsyncStatus s)
            {
                if (s == AsyncStatus.Completed) t.TrySetResult(o.GetResults());
                else if (s == AsyncStatus.Error) t.TrySetException(o.ErrorCode);
                else t.TrySetCanceled();
            };
            return t.Task;
        }

        public static Task Wait(this IAsyncAction op)
        {
            var t = new TaskCompletionSource<bool>();
            op.Completed = delegate(IAsyncAction o, AsyncStatus s)
            {
                if (s == AsyncStatus.Completed) t.TrySetResult(true);
                else if (s == AsyncStatus.Error) t.TrySetException(o.ErrorCode);
                else t.TrySetCanceled();
            };
            return t.Task;
        }
    }
}
