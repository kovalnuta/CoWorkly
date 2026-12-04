using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using CoWorkly.Data;
using CoWorkly.Models;
using Microsoft.EntityFrameworkCore;

namespace CoWorkly.Services;

/// <summary>A login ticket for the current Windows profile. Replacing a user's password invalidates the ticket.</summary>
internal sealed class RememberedLogin(string path)
{
    internal static RememberedLogin Local { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CoWorkly", "login.v1"));
    private static readonly byte[] Purpose = Encoding.UTF8.GetBytes("CoWorkly.RememberedLogin.v1");

    private static byte[] Stamp(User user)
    {
        // Bind the ticket to this credential without persisting the password or its database hash.
        return HMACSHA256.HashData(Encoding.UTF8.GetBytes(user.PasswordHash), Purpose);
    }

    internal void Save(User user)
    {
        var ticket = new byte[sizeof(int) + SHA256.HashSizeInBytes];
        BinaryPrimitives.WriteInt32LittleEndian(ticket, user.Id);
        Stamp(user).CopyTo(ticket, sizeof(int));
        var encrypted = ProtectedData.Protect(ticket, Purpose, DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, encrypted);
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    internal User? Restore(AppDbContext db)
    {
        byte[] ticket;
        try
        {
            ticket = ProtectedData.Unprotect(File.ReadAllBytes(path), Purpose, DataProtectionScope.CurrentUser);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return null;
        }
        if (ticket.Length != sizeof(int) + SHA256.HashSizeInBytes) return null;
        int id = BinaryPrimitives.ReadInt32LittleEndian(ticket);
        var user = db.Users.AsNoTracking().SingleOrDefault(u => u.Id == id);
        return user != null && CryptographicOperations.FixedTimeEquals(ticket.AsSpan(sizeof(int)), Stamp(user))
            ? user : null;
    }

    internal void Forget()
    {
        try { File.Delete(path); }
        catch (DirectoryNotFoundException) { }
    }
}
