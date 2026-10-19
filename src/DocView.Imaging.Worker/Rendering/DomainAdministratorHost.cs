using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;
using DocView.Imaging.Contracts;

namespace DocView.Imaging.Worker;

/// <summary>Прежняя прямая проверка memberOf в ограниченном управляемом процессе; без SQL, изменения групп и COM интерфейса.</summary>
internal static class DomainAdministratorHost
{
    [DllImport("activeds.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int ADsGetObject(string path, ref Guid iid, [MarshalAs(UnmanagedType.IDispatch)] out object value);
    internal static int Run()
    {
        using var input = Console.OpenStandardInput(); using var output = Console.OpenStandardOutput(); Console.SetError(TextWriter.Null);
        byte[] prefix = new byte[4];
        try
        {
            input.ReadExactly(prefix); int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length is < 1 or > 256) return 3;
            byte[] json = new byte[length]; input.ReadExactly(json);
            using var request = JsonDocument.Parse(json);
            if (request.RootElement.ValueKind != JsonValueKind.Object || request.RootElement.EnumerateObject().Any() || input.ReadByte() != -1) return 3;
            bool allowed = OperatingSystem.IsWindows() && ReadMembership();
            json = JsonSerializer.SerializeToUtf8Bytes(new DomainAdministratorReply(allowed));
            BinaryPrimitives.WriteInt32LittleEndian(prefix, json.Length); output.Write(prefix); output.Write(json); output.Flush(); return 0;
        }
        catch { return 4; }
    }
    private static bool ReadMembership()
    {
        if (!OperatingSystem.IsWindows()) return false;
        object? root = null, connection = null, command = null, rows = null;
        try
        {
            Guid iid = new("00020400-0000-0000-C000-000000000046");
            Marshal.ThrowExceptionForHR(ADsGetObject("LDAP://RootDSE", ref iid, out var rootObject)); root = rootObject;
            string naming = (string)((dynamic)root).Get("defaultNamingContext");
            if (string.IsNullOrEmpty(naming) || naming.Contains(';')) return false;
            connection = Activator.CreateInstance(Type.GetTypeFromProgID("ADODB.Connection", true)!);
            ((dynamic)connection!).Provider = "ADsDSOObject"; ((dynamic)connection).Open("Active Directory Provider");
            command = Activator.CreateInstance(Type.GetTypeFromProgID("ADODB.Command", true)!);
            ((dynamic)command!).ActiveConnection = connection; ((dynamic)command).CommandTimeout = 20;
            string user = Environment.UserName.Replace("\\", "\\5c").Replace("*", "\\2a").Replace("(", "\\28").Replace(")", "\\29").Replace("\0", "\\00");
            ((dynamic)command).CommandText = $"<LDAP://{naming}>;(&(objectCategory=person)(objectClass=user)(samaccountname={user}));memberOf;subtree";
            object affected = Type.Missing; rows = ((dynamic)command).Execute(out affected);
            if (((dynamic)rows).EOF) return false;
            object groups = ((dynamic)rows).Fields["memberOf"].Value;
            bool allowed = groups is Array values && values.Cast<object>().OfType<string>().Any(group => group.ToLower().Contains("cn=domain admins")) ||
                groups is string single && single.ToLower().Contains("cn=domain admins");
            ((dynamic)rows).MoveNext(); return allowed && ((dynamic)rows).EOF;
        }
        catch { return false; }
        finally
        {
            foreach (var value in new[] { rows, command, connection, root })
                if (value is not null && Marshal.IsComObject(value)) try { Marshal.FinalReleaseComObject(value); } catch { }
        }
    }
}
