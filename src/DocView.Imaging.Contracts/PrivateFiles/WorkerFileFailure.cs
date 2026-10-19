using System.ComponentModel;

namespace DocView.Imaging.Contracts;

/// <summary>Числовое подтверждение файловой системы Windows для закрытых ответов рабочего процесса; сообщение, путь и граф исключения не пересекают межпроцессную границу.</summary>
public static class WorkerFileFailure
{
    /// <summary>Фиксирует первый фактический код Win32 ограниченной цепочки причин, сохраняя различия совместного доступа, блокировки и ACL.</summary>
    public static int? Capture(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        for (int depth = 0; error is not null && depth < 16; depth++, error = error.InnerException!)
        {
            if (error is Win32Exception { NativeErrorCode: > 0 and <= 65535 } native)
                return unchecked((int)0x80070000) | native.NativeErrorCode;
            if (IsValid(error.HResult)) return error.HResult;
        }
        return null;
    }
    /// <summary>Принимаются только ошибочные значения HRESULT_FROM_WIN32; отсутствие прежних полей сохраняет совместимость.</summary>
    public static bool IsValid(int? value) => value is null || ((uint)value.Value & 0xFFFF0000u) == 0x80070000u && (value.Value & 0xFFFF) != 0;
}
