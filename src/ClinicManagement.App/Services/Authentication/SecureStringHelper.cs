using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text;

namespace ClinicManagement.App.Services.Authentication;

internal delegate TResult ReadOnlyCharSpanFunc<out TResult>(ReadOnlySpan<char> chars);

internal static class SecureStringHelper
{
    public static TResult UseChars<TResult>(SecureString secureString, ReadOnlyCharSpanFunc<TResult> action)
    {
        ArgumentNullException.ThrowIfNull(secureString);
        ArgumentNullException.ThrowIfNull(action);

        var unmanagedPtr = IntPtr.Zero;
        char[]? chars = null;

        try
        {
            unmanagedPtr = Marshal.SecureStringToGlobalAllocUnicode(secureString);
            chars = new char[secureString.Length];
            Marshal.Copy(unmanagedPtr, chars, 0, chars.Length);
            return action(chars);
        }
        finally
        {
            if (chars is not null)
            {
                Array.Clear(chars, 0, chars.Length);
            }

            if (unmanagedPtr != IntPtr.Zero)
            {
                Marshal.ZeroFreeGlobalAllocUnicode(unmanagedPtr);
            }
        }
    }

    public static bool AreEqual(SecureString first, SecureString second)
    {
        if (first is null || second is null)
        {
            return false;
        }

        byte[]? firstBytes = null;
        byte[]? secondBytes = null;
        try
        {
            firstBytes = UseChars(first, GetUtf8Bytes);
            secondBytes = UseChars(second, GetUtf8Bytes);
            return CryptographicOperations.FixedTimeEquals(firstBytes, secondBytes);
        }
        finally
        {
            if (firstBytes is not null)
            {
                CryptographicOperations.ZeroMemory(firstBytes);
            }

            if (secondBytes is not null)
            {
                CryptographicOperations.ZeroMemory(secondBytes);
            }
        }
    }

    private static byte[] GetUtf8Bytes(ReadOnlySpan<char> chars)
    {
        var bytes = new byte[Encoding.UTF8.GetByteCount(chars)];
        Encoding.UTF8.GetBytes(chars, bytes);
        return bytes;
    }
}
