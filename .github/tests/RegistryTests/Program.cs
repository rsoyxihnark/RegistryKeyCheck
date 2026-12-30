using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

const string TestKey = @"Software\RegistryKeyCheckTest";
const string LmKey = @"SOFTWARE\RegistryKeyCheckTest";
string dll = Path.GetFullPath(args[0]);
Type viewModels = Assembly.LoadFrom(dll).GetType("RegistryKey_Check.ViewModels", true)!;
string work = Path.Combine(Path.GetTempPath(), "RegistryKeyCheckTest");
int failures = 0;

void Check(bool ok, string what)
{
    Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
    if (!ok)
    {
        failures++;
    }
}

int RunProcess(string file, string arguments)
{
    ProcessStartInfo info = new ProcessStartInfo(file) { Arguments = arguments, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
    using Process process = Process.Start(info)!;
    process.StandardOutput.ReadToEnd();
    process.StandardError.ReadToEnd();
    process.WaitForExit();
    return process.ExitCode;
}

int RunCmd(string line)
{
    Directory.CreateDirectory(work);
    string batch = Path.Combine(work, "Line.cmd");
    File.WriteAllText(batch, "@echo off\r\n" + line + "\r\nexit /b %errorlevel%\r\n");
    return RunProcess("cmd.exe", "/c \"" + batch + "\"");
}

RegistryKey LocalMachine(RegistryView view)
{
    return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
}

void CleanUp()
{
    Registry.CurrentUser.DeleteSubKeyTree(TestKey, false);
    Registry.CurrentUser.DeleteValue("RegistryKeyCheckTestValue", false);
    foreach (RegistryView view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
    {
        using RegistryKey lm = LocalMachine(view);
        lm.DeleteSubKeyTree(LmKey, false);
    }
}

IEnumerable Rows()
{
    return (IEnumerable)viewModels.GetField("ObsColl_RegCommands")!.GetValue(null)!;
}

int NonRegCount()
{
    return ((IEnumerable)viewModels.GetField("ObsColl_Non_RegCommands")!.GetValue(null)!).Cast<object>().Count();
}

string Field(string line, string name)
{
    foreach (object row in Rows())
    {
        Type type = row.GetType();
        if ((string)type.GetProperty("ListLineString")!.GetValue(row)! == line)
        {
            return (string)type.GetProperty(name)!.GetValue(row)!;
        }
    }
    return "missing";
}

string Detail(string line)
{
    return Field(line, "ComplianceDetails");
}

List<(string Line, string Status, string Data, string Result)> Run(string[] list, string[] ignore, bool execute)
{
    Directory.CreateDirectory(work);
    File.WriteAllLines(Path.Combine(work, "List.txt"), list);
    File.WriteAllLines(Path.Combine(work, "Ignore.txt"), ignore);
    Directory.SetCurrentDirectory(work);
    viewModels.GetMethod("ReadListFile")!.Invoke(null, null);
    viewModels.GetMethod("QueryFromRegEdit")!.Invoke(null, null);
    if (execute)
    {
        viewModels.GetMethod("ExecuteMissingCommands")!.Invoke(null, null);
        viewModels.GetMethod("QueryFromRegEdit")!.Invoke(null, null);
    }
    List<(string, string, string, string)> rows = new List<(string, string, string, string)>();
    foreach (object row in Rows())
    {
        Type type = row.GetType();
        rows.Add(((string)type.GetProperty("ListLineString")!.GetValue(row)!, (string)type.GetProperty("ListMatchWithRegEdit")!.GetValue(row)!, (string)type.GetProperty("RegEditValueData")!.GetValue(row)!, (string)type.GetProperty("ExecuteResult")!.GetValue(row)!));
    }
    return rows;
}

CleanUp();
try
{
    string a = @"HKCU\Software\RegistryKeyCheckTest\A";
    string lmPath = @"HKLM\SOFTWARE\RegistryKeyCheckTest";
    using (RegistryKey va = Registry.CurrentUser.CreateSubKey(TestKey + @"\A\VA"))
    {
        va.SetValue("One", "1");
        va.SetValue("Two", 2, RegistryValueKind.DWord);
        va.CreateSubKey("Child").Dispose();
    }
    string expCaret = $"reg add \"{a}\" /v \"ExpCaret\" /t REG_EXPAND_SZ /d ^%SystemRoot^%\\system32 /f";
    string defaultOnlyLine = $"reg add \"{a}\\DefaultOnly\" /t REG_DWORD /d 5 /f";
    string expPercent = $"reg add \"{a}\" /v \"ExpPercent\" /t REG_EXPAND_SZ /d %%SystemRoot%%\\system32 /f";
    string lonePercent = $"reg add \"{a}\" /v \"Lone\" /d \"https://google.com/search?q=%s\" /f";
    string[] regExe =
    {
        $"reg add \"{a}\" /v \"KucukbuyuK\" /t REG_SZ /d \"test\" /f",
        $"reg add \"{a}\" /v \"Attr\" /t REG_DWORD /d \"0xb0940064\" /f",
        $"reg add \"{a}\" /v \"Small\" /t REG_DWORD /d \"0xa\" /f",
        $"reg add \"{a}\" /v \"Big\" /t REG_DWORD /d 4294967295 /f",
        $"reg add \"{a}\" /v \"Bin\" /t REG_BINARY /d 1a3761592352350c7a5f /f",
        $"reg add \"{a}\" /v \"Zero\" /t REG_BINARY /d \"00\" /f",
        $"reg add \"{a}\\command\" /ve /d \"regedit.exe \"%1\"\" /f",
        $"reg add \"{a}\\command2\" /ve /d \"\\\"C:\\Program Files\\x.exe\\\" \\\"%1\\\"\" /f",
        $"reg add \"{a}\" /v \"Q\" /t REG_QWORD /d 0x10 /f",
        $"reg add \"{a}\" /v \"M\" /t REG_MULTI_SZ /d \"a\\0b\" /f",
        $"reg add \"{a}\" /v \"Spaces\" /d \"a  b\" /f",
        $"reg add {a} /v Unquoted /t REG_SZ /d plain /f",
        $"reg add \"{a}\\OnlyKey\" /f",
        $"reg add \"{a}\" /v \"Exp\" /t REG_EXPAND_SZ /d \"%SystemRoot%\\system32\" /f",
        $"reg add \"{a}\" /v \"ExpProgramFiles\" /t REG_EXPAND_SZ /d \"%ProgramFiles%\\Test\" /f",
        $"reg add \"{a}\" /v \"Odd\" /t REG_BINARY /d abc /f",
        $"reg add \"{a}\" /v \"None\" /t REG_NONE /d \"deadbeef\" /f",
        $"reg add \"{a}\" /v \"MS\" /t REG_MULTI_SZ /s \",\" /d \"a,b\" /f",
        $"reg delete \"{a}\\VA\" /va /f",
        $"reg add \"{lmPath}\" /v \"View\" /d \"32\" /f /reg:32",
        $"reg add \"{lmPath}\" /v \"View\" /d \"64\" /f /reg:64",
        defaultOnlyLine,
        $"reg add \"{a}\" /v \"QNoData\" /t REG_QWORD /f",
        $"reg add \"{a}\" /v \"MEmpty\" /t REG_MULTI_SZ /d \"\" /f",
        $"reg add \"{a}\" /v \"MSlash\" /t REG_MULTI_SZ /s \"#\" /d \"two\\0#strings\" /f",
        $"reg add \"{a}\" /v \"MOnlySep\" /t REG_MULTI_SZ /d \"\\0\" /f",
        expCaret,
        $"reg add \"{a}\" /v \"SzVar\" /d \"%SystemRoot%\\x\" /f",
        expPercent,
        lonePercent,
        $"reg add \"{a}\" /v \"Twice\" /d \"100%%\" /f",
        $"reg add \"{a}\" /v \"Unset\" /d \"a%RegistryKeyCheckUnset%b\" /f",
        $"reg add \"{a}\" /v \"Args\" /d \"x%1%*y\" /f",
        $"reg add \"{a}\" /v \"Cut\" /d \"%SystemRoot:~0,2%\" /f",
        $"reg add \"{a}\" /v \"Swap\" /d \"%SystemRoot:Windows=Win%\" /f"
    };
    foreach (string line in regExe)
    {
        Check(RunCmd(line) == 0, "reg.exe ran " + line);
    }
    Check(RunCmd($"reg add \"{a}\" /v \"NoData\" /t REG_DWORD /f") != 0, "reg.exe refuses a REG_DWORD line with no /d");
    string expRaw = $"add \"{a}\" /v \"ExpRaw\" /t REG_EXPAND_SZ /d \"%SystemRoot%\\system32\" /f";
    Check(RunProcess("reg.exe", expRaw) == 0, "reg.exe ran without cmd reg " + expRaw);
    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(TestKey + @"\A")!)
    {
        Check((string?)key.GetValue("ExpRaw", null, RegistryValueOptions.DoNotExpandEnvironmentNames) == @"%SystemRoot%\system32", "reg.exe kept %SystemRoot% in ExpRaw");
        Check(((byte[])key.GetValue("Odd")!).SequenceEqual(new byte[] { 0x0a, 0xbc }), "reg.exe wrote REG_BINARY abc as 0a bc: " + Convert.ToHexString((byte[])key.GetValue("Odd")!));
        Check(((string[])key.GetValue("MS")!).SequenceEqual(new[] { "a", "b" }), "reg.exe split REG_MULTI_SZ a,b with /s");
        Check(key.GetValue("QNoData") is long qNoData && qNoData == 0, "reg.exe wrote 0 for a REG_QWORD line with no /d");
        Check(key.GetValue("MEmpty") is string[] mEmpty && mEmpty.Length == 0, "reg.exe wrote empty REG_MULTI_SZ data as no strings");
        Check(key.GetValue("MSlash") is string[] mSlash && mSlash.SequenceEqual(new[] { @"two\0", "strings" }), @"reg.exe split two\0#strings with /s # into two\0 and strings");
        Check(key.GetValue("MOnlySep") is string[] mOnlySep && mOnlySep.SequenceEqual(new[] { string.Empty }), @"reg.exe wrote REG_MULTI_SZ \0 as one empty string");
        Check((string?)key.GetValue("ExpPercent", null, RegistryValueOptions.DoNotExpandEnvironmentNames) == @"%SystemRoot%\system32", "reg.exe run from a batch file kept %SystemRoot% in ExpPercent written as %%SystemRoot%%");
        Check((string?)key.GetValue("SzVar") == Environment.ExpandEnvironmentVariables(@"%SystemRoot%\x"), "reg.exe run from a batch file filled in %SystemRoot% in SzVar: " + key.GetValue("SzVar"));
        Check((string?)key.GetValue("Lone") == "https://google.com/search?q=s", "reg.exe run from a batch file dropped the lone % of search?q=%s: " + key.GetValue("Lone"));
        Check((string?)key.GetValue("Twice") == "100%" && (string?)key.GetValue("Unset") == "ab" && (string?)key.GetValue("Args") == "xy", "reg.exe run from a batch file read %%, an unset variable and %1 %* as " + key.GetValue("Twice") + " " + key.GetValue("Unset") + " " + key.GetValue("Args"));
    }
    using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(TestKey + @"\A\DefaultOnly"))
    {
        Check(key?.GetValue("") is int defaultOnly && defaultOnly == 5, "reg.exe wrote 5 into (Default) for a line with /t and /d but no /v");
    }
    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(TestKey + @"\A\VA")!)
    {
        Check(key.GetValueNames().Length == 0 && key.OpenSubKey("Child") != null, "reg.exe /va deleted the values of VA and kept its subkey");
    }
    Type model = viewModels.Assembly.GetType("RegistryKey_Check.ModelRegCommand", true)!;
    MethodInfo regEditPath = viewModels.GetMethod("RegEditPath", BindingFlags.NonPublic | BindingFlags.Static)!;
    string JumpPath(string subKey, RegistryView view)
    {
        object mo = Activator.CreateInstance(model)!;
        model.GetProperty("ListBaseKey")!.SetValue(mo, "HKLM");
        model.GetProperty("ListSubKey")!.SetValue(mo, subKey);
        model.GetProperty("ListView")!.SetValue(mo, view);
        return (string?)regEditPath.Invoke(null, new[] { mo }) ?? "null";
    }
    string jump32 = JumpPath(LmKey, RegistryView.Registry32);
    Check(string.Equals(jump32, @"Computer\HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\RegistryKeyCheckTest", StringComparison.OrdinalIgnoreCase), "Jump to RegEdit opens the 32-bit key of a /reg:32 line: " + jump32);
    string jump64 = JumpPath(LmKey, RegistryView.Registry64);
    Check(string.Equals(jump64, @"Computer\HKEY_LOCAL_MACHINE\SOFTWARE\RegistryKeyCheckTest", StringComparison.OrdinalIgnoreCase), "Jump to RegEdit opens the 64-bit key of a /reg:64 line: " + jump64);
    string jumpMissing = JumpPath(LmKey + @"\Missing", RegistryView.Registry32);
    Check(string.Equals(jumpMissing, @"Computer\HKEY_LOCAL_MACHINE\SOFTWARE\RegistryKeyCheckTest\Missing", StringComparison.OrdinalIgnoreCase), "Jump to RegEdit keeps the plain path of a missing /reg:32 key: " + jumpMissing);
    string[] listA = regExe.Concat(new[]
    {
        "reg add \"HKEY_CURRENT_USER\\software\\registrykeychecktest\\a\" /v \"KUCUKbuyuK\" /t REG_SZ /d \"TEST\" /f",
        "reg add \"hkey_current_user\\Software\\RegistryKeyCheckTest\\A\" /v \"small\" /t reg_dword /d 10 /f",
        $"reg delete \"{a}\" /v \"NotThere\" /f",
        "reg delete \"HKCU\\Software\\RegistryKeyCheckTest\\Nope\" /f",
        $"reg.exe add \"{a}\" /v \"KucukbuyuK\" /t REG_SZ /d \"test\" /f",
        $"@reg add \"{a}\" /v \"Small\" /t REG_DWORD /d \"0xa\" /f"
    }).ToArray();
    foreach ((string line, string status, string data, string result) in Run(listA, Array.Empty<string>(), false))
    {
        Check(status == "True", "Query Registry says " + status + " for " + line + " [" + data + "]");
        Check(Detail(line).EndsWith("Compliant"), "Details says " + Detail(line) + " for " + line);
    }
    Check(Field(expPercent, "ListValueData") == @"%SystemRoot%\system32" && Field(expPercent, "RegEditValueData") == @"%SystemRoot%\system32", "Expected and Actual show REG_EXPAND_SZ written as %%SystemRoot%% with the variable kept: " + Field(expPercent, "ListValueData") + " | " + Field(expPercent, "RegEditValueData"));
    Check(Field(lonePercent, "ListValueData") == "https://google.com/search?q=s", "Expected drops the lone % of search?q=%s like a batch file: " + Field(lonePercent, "ListValueData"));
    Check(Field(defaultOnlyLine, "RegEditValueData") == "0x00000005 (5)", "A line with /t and /d but no /v checks the (Default) value: " + Field(defaultOnlyLine, "RegEditValueData"));

    string[] listU = { "rem first line", $"reg add \"{a}\" /v \"Attr\" /t REG_DWORD /d \"0xb0940064\" /f", "", $"reg delete \"{a}\\OnlyKey\" /f" };
    Run(listU, Array.Empty<string>(), false);
    List<string> regUids = Rows().Cast<object>().Select(r => r.GetType().GetProperty("ListId")!.GetValue(r)!.ToString() + " " + r.GetType().GetProperty("ListFullPath")!.GetValue(r)).ToList();
    List<string> nonRegUids = ((IEnumerable)viewModels.GetField("ObsColl_Non_RegCommands")!.GetValue(null)!).Cast<object>().Select(r => r.GetType().GetProperty("ListId")!.GetValue(r)!.ToString()!).ToList();
    Check(regUids.SequenceEqual(new[] { @"2 HKCU\Software\RegistryKeyCheckTest\A", @"4 HKCU\Software\RegistryKeyCheckTest\A\OnlyKey" }), "UID and Full Path of the reg lines: " + string.Join(" | ", regUids));
    Check(nonRegUids.SequenceEqual(new[] { "1", "3" }), "UID of the other lines: " + string.Join(" | ", nonRegUids));
    MethodInfo shown = viewModels.GetMethod("Shown")!;
    Check((string)shown.Invoke(null, new object[] { "This_field_is_NULL" })! == string.Empty && (string)shown.Invoke(null, new object[] { "x" })! == "x", "An empty field shows as a blank cell");
    MethodInfo valueNameShown = viewModels.GetMethod("ValueNameShown")!;
    Check((string)valueNameShown.Invoke(null, new object[] { string.Empty })! == "(Default)" && (string)valueNameShown.Invoke(null, new object[] { "This_field_is_NULL" })! == string.Empty && (string)valueNameShown.Invoke(null, new object[] { "x" })! == "x", "The Value column shows (Default) for the default value and stays blank for a line with no value");

    string b = @"HKCU\Software\RegistryKeyCheckTest\B";
    using (RegistryKey key = Registry.CurrentUser.CreateSubKey(TestKey + @"\B"))
    {
        key.SetValue("Name", "old");
        key.SetValue("DelVal", "x");
        key.CreateSubKey("Sub").Dispose();
    }
    string ignored = $"reg add \"{b}\" /v \"Ignored\" /d \"x\" /f";
    string[] listB =
    {
        $"reg add \"{b}\" /v \"NAME\" /d \"new\" /f",
        $"reg add \"{b}\" /v \"Attr\" /t REG_DWORD /d \"0xb0940064\" /f",
        $"reg add \"{b}\" /v \"Q\" /t REG_QWORD /d 0x10 /f",
        $"reg add \"{b}\" /v \"Bin\" /t REG_BINARY /d 0a0b /f",
        $"reg add \"{b}\" /v \"M\" /t REG_MULTI_SZ /d \"a\\0b\" /f",
        $"reg add \"{b}\\command\" /ve /d \"regedit.exe \"%1\"\" /f",
        $"reg add \"{b}\" /v \"ExpRaw\" /t REG_EXPAND_SZ /d \"%%SystemRoot%%\\system32\" /f",
        $"reg add \"{b}\" /v \"MS\" /t REG_MULTI_SZ /s \",\" /d \"a,b\" /f",
        $"reg add \"{b}\" /v \"None\" /t REG_NONE /d \"deadbeef\" /f",
        $"reg delete \"{b}\" /v \"DELVAL\" /f",
        $"reg delete \"{b}\\Sub\" /f",
        $"reg add \"{b}\\DefaultData\" /d \"x\" /f",
        $"reg add \"{b}\" /v \"QNoData\" /t REG_QWORD /f",
        $"reg add \"{b}\" /v \"MEmpty\" /t REG_MULTI_SZ /d \"\" /f",
        $"reg add \"{b}\" /v \"MSlash\" /t REG_MULTI_SZ /s \"#\" /d \"two\\0#strings\" /f",
        $"reg add \"{b}\" /v \"MOnlySep\" /t REG_MULTI_SZ /d \"\\0\" /f",
        $"reg add \"{b}\" /v \"ExpCaret\" /t REG_EXPAND_SZ /d ^%SystemRoot^%\\system32 /f",
        $"reg add \"{b}\" /v \"SzVar\" /d \"%SystemRoot%\\x\" /f",
        ignored
    };
    Dictionary<string, string> detailsB = new Dictionary<string, string>
    {
        [listB[0]] = "Value data differs",
        [listB[1]] = "Value not found in Registry",
        [listB[9]] = "Value still exists in Registry",
        [listB[10]] = "Key still exists in Registry",
        [ignored] = "On the Ignore List"
    };
    foreach ((string line, string status, string data, string result) in Run(listB, new[] { ignored }, false))
    {
        Check(status == (line == ignored ? "Ignored" : "False"), "Before Execute Missing Commands " + status + " for " + line);
        if (detailsB.TryGetValue(line, out string? expected))
        {
            Check(Detail(line) == expected, "Details says " + Detail(line) + " for " + line);
        }
    }
    foreach ((string line, string status, string data, string result) in Run(listB, new[] { ignored }, true))
    {
        Check(status == (line == ignored ? "Ignored" : "True"), "After Execute Missing Commands " + status + " for " + line + " [" + data + "]");
        Check(result == (line == ignored ? string.Empty : "successful"), "Execute Result says " + result + " for " + line);
        Check(Detail(line) == (line == ignored ? "On the Ignore List" : "Compliant"), "Details says " + Detail(line) + " after Execute Missing Commands for " + line);
    }
    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(TestKey + @"\B")!)
    {
        Check((string?)key.GetValue("Name") == "new", "NAME changed the existing Name value");
        Check(key.GetValueNames().Count(n => n.Equals("name", StringComparison.OrdinalIgnoreCase)) == 1, "Name was not added twice");
        Check(unchecked((uint)(int)key.GetValue("Attr")!) == 0xb0940064, "REG_DWORD 0xb0940064 was written");
        Check((long)key.GetValue("Q")! == 16, "REG_QWORD 0x10 was written");
        Check(((byte[])key.GetValue("Bin")!).SequenceEqual(new byte[] { 0x0a, 0x0b }), "REG_BINARY 0a0b was written as two bytes");
        Check(((string[])key.GetValue("M")!).SequenceEqual(new[] { "a", "b" }), "REG_MULTI_SZ a and b were written");
        Check(key.GetValue("DelVal") == null, "DELVAL deleted DelVal");
        Check(key.OpenSubKey("Sub") == null, "Sub key was deleted");
        Check(key.GetValue("Ignored") == null, "Ignored row was not executed");
        Check((string?)key.GetValue("ExpRaw", null, RegistryValueOptions.DoNotExpandEnvironmentNames) == @"%SystemRoot%\system32", "REG_EXPAND_SZ written as %%SystemRoot%% was written with %SystemRoot% kept");
        Check(((string[])key.GetValue("MS")!).SequenceEqual(new[] { "a", "b" }), "REG_MULTI_SZ a,b with /s was written as a and b");
        using RegistryKey regExeKey = Registry.CurrentUser.OpenSubKey(TestKey + @"\A")!;
        Check(((byte[])key.GetValue("None")!).SequenceEqual((byte[])regExeKey.GetValue("None")!), "REG_NONE was written the same as reg.exe: " + Convert.ToHexString((byte[])regExeKey.GetValue("None")!));
        Check(key.GetValue("QNoData") is long qNoData && qNoData == 0, "Execute Missing Commands wrote 0 for a REG_QWORD line with no /d");
        foreach (string name in new[] { "MEmpty", "MSlash", "MOnlySep" })
        {
            Check(key.GetValue(name) is string[] written && regExeKey.GetValue(name) is string[] fromRegExe && written.SequenceEqual(fromRegExe), "REG_MULTI_SZ " + name + " was written the same as reg.exe");
        }
        Check((string?)key.GetValue("ExpCaret", null, RegistryValueOptions.DoNotExpandEnvironmentNames) == (string?)regExeKey.GetValue("ExpCaret", null, RegistryValueOptions.DoNotExpandEnvironmentNames), "REG_EXPAND_SZ written as ^%SystemRoot^% was written the same as reg.exe run from a batch file: " + key.GetValue("ExpCaret", null, RegistryValueOptions.DoNotExpandEnvironmentNames));
        Check((string?)key.GetValue("SzVar") == (string?)regExeKey.GetValue("SzVar"), "REG_SZ with %SystemRoot% was written the same as reg.exe run from a batch file: " + key.GetValue("SzVar"));
    }
    using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(TestKey + @"\B\DefaultData"))
    {
        Check((string?)key?.GetValue("") == "x", "Execute Missing Commands wrote x into (Default) for a line with /d but no /v");
    }
    string typeLine = $"reg add \"{b}\" /v \"Name\" /t REG_DWORD /d 1 /f";
    string noKeyLine = $"reg add \"{b}\\NoSuchKey\" /v \"X\" /d \"1\" /f";
    Run(new[] { typeLine, noKeyLine }, Array.Empty<string>(), false);
    Check(Detail(typeLine) == "Value type differs", "Details says " + Detail(typeLine) + " for " + typeLine);
    Check(Detail(noKeyLine) == "Key not found in Registry", "Details says " + Detail(noKeyLine) + " for " + noKeyLine);

    string e = @"HKCU\Software\RegistryKeyCheckTest\E";
    using (RegistryKey key = Registry.CurrentUser.CreateSubKey(TestKey + @"\E"))
    {
        key.SetValue(string.Empty, "default");
        key.SetValue("V1", "1");
        key.SetValue("V2", 2, RegistryValueKind.DWord);
        key.CreateSubKey("Keep").Dispose();
    }
    string[] listE = { $"reg delete \"{e}\" /va /f" };
    foreach ((string line, string status, string data, string result) in Run(listE, Array.Empty<string>(), false))
    {
        Check(status == "False", "Before Execute Missing Commands " + status + " for " + line);
        Check(Detail(line) == "Key still has values in Registry", "Details says " + Detail(line) + " for " + line);
    }
    foreach ((string line, string status, string data, string result) in Run(listE, Array.Empty<string>(), true))
    {
        Check(status == "True", "After Execute Missing Commands " + status + " for " + line);
        Check(Detail(line) == "Compliant", "Details says " + Detail(line) + " after Execute Missing Commands for " + line);
    }
    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(TestKey + @"\E")!)
    {
        Check(key.GetValueNames().Length == 0, "/va deleted every value of E");
        Check(key.OpenSubKey("Keep") != null, "/va kept the subkey Keep of E");
    }

    string trueLine = $"reg add \"{a}\" /v \"KucukbuyuK\" /t REG_SZ /d \"test\" /f";
    string misspelled = "reg add \"HKEY_CURRENT_USR\\Software\\RegistryKeyCheckTest\\F\" /v \"x\" /d \"1\" /f";
    string badType = "reg add \"HKCU\\Software\\RegistryKeyCheckTest\\F\" /v \"Foo\" /t REG_FOO /d \"1\" /f";
    string misspelledDelete = "reg delete \"HKEY_CURRENT_USR\\Software\\RegistryKeyCheckTest\\F\" /f";
    foreach ((string line, string status, string data, string result) in Run(new[] { trueLine, misspelled, badType, misspelledDelete }, Array.Empty<string>(), true))
    {
        Check(result == (line == trueLine ? string.Empty : "Error"), "Execute Result says " + result + " for " + line);
    }
    Check(Detail(misspelledDelete).EndsWith("Base key is not one the Registry has"), "Details says " + Detail(misspelledDelete) + " for " + misspelledDelete);
    Check(Registry.CurrentUser.OpenSubKey(TestKey + @"\F") == null, "REG_FOO did not create its key");

    MethodInfo refusedByWindows = viewModels.GetMethod("RefusedByWindows", BindingFlags.NonPublic | BindingFlags.Static)!;
    string Refused(string baseKey, Exception ex)
    {
        object refusedModel = Activator.CreateInstance(model)!;
        model.GetProperty("ListBaseKey")!.SetValue(refusedModel, baseKey);
        return (string)refusedByWindows.Invoke(null, new object[] { refusedModel, ex })!;
    }
    string denied = Refused("HKCR", new UnauthorizedAccessException(@"Access to the registry key 'HKEY_CLASSES_ROOT\csc' is denied."));
    Check(denied == "Access denied.", "A line Windows will not let through says Access denied: " + denied);
    string noSid = Refused("HKEY_USERS", new IOException("The parameter is incorrect."));
    Check(noSid == "SID Key not found in Registry. Parameter is incorrect.", "A line under a SID the Registry does not have says so: " + noSid);
    string badMake = Refused("HKCU", new IOException("The parameter is incorrect."));
    Check(badMake == "Parameter is incorrect.", "A key Windows will not make says what Windows said: " + badMake);
    Check(Refused("HKCU", new InvalidOperationException("broken")).Length == 0, "A fault in RegistryKey Check still goes to Log.txt: " + Refused("HKCU", new InvalidOperationException("broken")));
    object refusedRow = Activator.CreateInstance(model)!;
    model.GetProperty("ListMatchWithRegEdit")!.SetValue(refusedRow, "False");
    model.GetProperty("ComplianceReason")!.SetValue(refusedRow, "Key still exists in Registry");
    model.GetProperty("ExecuteRefusal")!.SetValue(refusedRow, denied);
    string refusedDetails = (string)model.GetProperty("ComplianceDetails")!.GetValue(refusedRow)!;
    Check(refusedDetails == "Access denied.", "Details says only why Windows refused the line: " + refusedDetails);
    model.GetProperty("ListMatchWithRegEdit")!.SetValue(refusedRow, "True");
    model.GetProperty("ComplianceReason")!.SetValue(refusedRow, "Compliant");
    string fixedDetails = (string)model.GetProperty("ComplianceDetails")!.GetValue(refusedRow)!;
    model.GetProperty("ListMatchWithRegEdit")!.SetValue(refusedRow, "Ignored");
    model.GetProperty("ComplianceReason")!.SetValue(refusedRow, "On the Ignore List");
    string ignoredDetails = (string)model.GetProperty("ComplianceDetails")!.GetValue(refusedRow)!;
    Check(fixedDetails == "Compliant" && ignoredDetails == "On the Ignore List", "Details stops saying why Windows refused a line once it is Compliant or ignored: " + fixedDetails + " | " + ignoredDetails);

    string lockedLine = @"reg add ""HKCU\Software\RegistryKeyCheckTest\Locked"" /v ""X"" /d ""1"" /f";
    string logFile = Path.Combine(work, "Log.txt");
    long LogLength() => File.Exists(logFile) ? new FileInfo(logFile).Length : 0;
    long logBefore = LogLength();
    void WhileDenied(string subKey, RegistryRights rights, Action run)
    {
        RegistryAccessRule deny = new RegistryAccessRule(WindowsIdentity.GetCurrent().User!, rights, AccessControlType.Deny);
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(TestKey + @"\" + subKey);
        RegistrySecurity security = key.GetAccessControl();
        security.AddAccessRule(deny);
        key.SetAccessControl(security);
        try
        {
            run();
        }
        finally
        {
            security.RemoveAccessRule(deny);
            key.SetAccessControl(security);
        }
    }
    WhileDenied("Locked", RegistryRights.QueryValues, () => Run(new[] { lockedLine }, Array.Empty<string>(), false));
    Check(Detail(lockedLine) == "Access denied." && LogLength() == logBefore, "A key Windows will not let Query Registry read says Access denied and writes nothing into Log.txt: " + Detail(lockedLine));
    string guardedLine = @"reg delete ""HKCU\Software\RegistryKeyCheckTest\Guarded"" /f";
    List<(string Line, string Status, string Data, string Result)> rowsGuarded = new List<(string Line, string Status, string Data, string Result)>();
    WhileDenied("Guarded", RegistryRights.SetValue, () => rowsGuarded = Run(new[] { guardedLine }, Array.Empty<string>(), true));
    using (RegistryKey? guarded = Registry.CurrentUser.OpenSubKey(TestKey + @"\Guarded"))
    {
        Check(rowsGuarded.Count == 1 && rowsGuarded[0].Result == "refused" && Detail(guardedLine) == "Access denied." && guarded != null, "A key Windows will not let Execute Missing Commands delete says refused and Access denied: " + string.Join(" | ", rowsGuarded.Select(r => r.Status + " " + r.Result)) + " " + Detail(guardedLine));
    }
    MethodInfo deleteValue = viewModels.GetMethod("DeleteValue", BindingFlags.NonPublic | BindingFlags.Static)!;
    string DeleteThrows(RegistryKey key, string name)
    {
        try
        {
            deleteValue.Invoke(null, new object[] { key, name });
            return "nothing";
        }
        catch (TargetInvocationException ex)
        {
            return ex.InnerException!.GetType().Name;
        }
    }
    using (RegistryKey gone = Registry.CurrentUser.CreateSubKey(TestKey + @"\Gone"))
    {
        gone.SetValue("V", "1");
        string missing = DeleteThrows(gone, "NotThere");
        Registry.CurrentUser.DeleteSubKeyTree(TestKey + @"\Gone");
        string notDeleted = DeleteThrows(gone, "V");
        Check(missing == "nothing" && notDeleted == "IOException", "Execute Missing Commands passes over a value already gone and reports a value Windows did not delete: " + missing + " | " + notDeleted);
    }
    string resetLocked = @"reg delete ""HKCU\Software\RegistryKeyCheckTest\RL"" /f";
    string[] listResetLocked = { resetLocked, @"reg add ""HKCU\Software\RegistryKeyCheckTest\RL"" /v ""A"" /d ""new"" /f", @"reg add ""HKCU\Software\RegistryKeyCheckTest\RL\Locked"" /v ""B"" /d ""1"" /f" };
    using (RegistryKey seedLocked = Registry.CurrentUser.CreateSubKey(TestKey + @"\RL"))
    {
        seedLocked.SetValue("A", "old");
    }
    long logBeforeReset = LogLength();
    WhileDenied(@"RL\Locked", RegistryRights.QueryValues, () => Run(listResetLocked, Array.Empty<string>(), false));
    Check(Detail(resetLocked) == "Access denied." && LogLength() == logBeforeReset, "A reg delete line whose key holds a subkey Windows will not let Query Registry read says Access denied and writes nothing into Log.txt: " + Detail(resetLocked));

    foreach (RegistryView view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
    {
        using RegistryKey lm = LocalMachine(view);
        lm.CreateSubKey(LmKey + @"\Del").Dispose();
    }
    string[] listG = { $"reg delete \"{lmPath}\\Del\" /reg:32 /f" };
    foreach ((string line, string status, string data, string result) in Run(listG, Array.Empty<string>(), false))
    {
        Check(status == "False", "Before Execute Missing Commands " + status + " for " + line);
    }
    foreach ((string line, string status, string data, string result) in Run(listG, Array.Empty<string>(), true))
    {
        Check(status == "True", "After Execute Missing Commands " + status + " for " + line);
    }
    using (RegistryKey lm32 = LocalMachine(RegistryView.Registry32))
    using (RegistryKey lm64 = LocalMachine(RegistryView.Registry64))
    {
        Check(lm32.OpenSubKey(LmKey + @"\Del") == null, "/reg:32 deleted the 32-bit Del key");
        Check(lm64.OpenSubKey(LmKey + @"\Del") != null, "/reg:32 kept the 64-bit Del key");
    }

    string caseLine = $"reg add \"{e}\" /v \"Case\" /d \"x\" /f";
    foreach ((string line, string status, string data, string result) in Run(new[] { caseLine }, new[] { caseLine.ToUpperInvariant() }, false))
    {
        Check(status == "Ignored", "Ignore.txt in upper case still ignores " + line + ": " + status);
    }

    string ignoreFile = Path.Combine(work, "Ignore.txt");
    Run(new[] { caseLine }, Array.Empty<string>(), false);
    File.AppendAllLines(ignoreFile, new[] { "typed by hand" });
    viewModels.GetMethod("AddToIgnoreList")!.Invoke(null, new[] { Rows() });
    string[] afterAdd = File.ReadAllLines(ignoreFile);
    Check(afterAdd.Contains("typed by hand") && afterAdd.Contains(caseLine), "Add to Ignore List kept the line typed into Ignore.txt by hand");
    File.AppendAllLines(ignoreFile, new[] { "typed by hand again" });
    viewModels.GetMethod("RemoveFromIgnoreList")!.Invoke(null, new[] { Rows() });
    string[] afterRemove = File.ReadAllLines(ignoreFile);
    Check(afterRemove.Contains("typed by hand") && afterRemove.Contains("typed by hand again") && !afterRemove.Contains(caseLine), "Remove from Ignore List kept the lines typed into Ignore.txt by hand");
    string twin = $"reg add \"{e}\" /v \"Twin\" /d \"x\" /f";
    Run(new[] { twin, twin.ToUpperInvariant() }, Array.Empty<string>(), false);
    Array firstTwin = Array.CreateInstance(model, 1);
    firstTwin.SetValue(Rows().Cast<object>().First(), 0);
    viewModels.GetMethod("AddToIgnoreList")!.Invoke(null, new object[] { firstTwin });
    Check(Rows().Cast<object>().All(row => Field((string)row.GetType().GetProperty("ListLineString")!.GetValue(row)!, "ListMatchWithRegEdit") == "Ignored"), "Add to Ignore List on one row also ignores the same line in other upper or lower case");
    viewModels.GetMethod("RemoveFromIgnoreList")!.Invoke(null, new object[] { firstTwin });
    Check(Rows().Cast<object>().All(row => Field((string)row.GetType().GetProperty("ListLineString")!.GetValue(row)!, "ListMatchWithRegEdit") == "Unknown"), "Remove from Ignore List on one row also stops ignoring the same line in other upper or lower case");
    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(TestKey + @"\B\command")!)
    {
        using RegistryKey regExeKey = Registry.CurrentUser.OpenSubKey(TestKey + @"\A\command")!;
        Check((string?)key.GetValue("") == (string?)regExeKey.GetValue(""), "Execute Missing Commands wrote the same as reg.exe: " + regExeKey.GetValue(""));
    }

    string h = @"HKCU\Software\RegistryKeyCheckTest\H";
    using (RegistryKey key = Registry.CurrentUser.CreateSubKey(TestKey + @"\H"))
    {
        key.SetValue("V", "1");
        key.CreateSubKey("Sub").Dispose();
    }
    string[] listH = { $"reg delete \"{h}\\Sub\" /f", $"reg delete \"{h}\\Sub\" /f", $"reg delete \"{h}\" /v \"V\" /f", $"reg delete \"{h}\" /v \"V\" /f" };
    foreach ((string line, string status, string data, string result) in Run(listH, Array.Empty<string>(), true))
    {
        Check(status == "True" && result == "successful", "Execute Missing Commands says " + status + " and " + result + " for " + line);
    }
    foreach (string line in listH)
    {
        Check(!Detail(line).Contains("List syntax warning"), "Two reg delete lines that remove the same key or value have no List syntax warning: " + Detail(line) + " for " + line);
    }

    string pd = @"HKCU\Software\RegistryKeyCheckTest\P";
    string[] listP =
    {
        $"reg add \"{pd}\\Early\" /v \"Z\" /d \"1\" /f",
        $"reg delete \"{pd}\" /f",
        $"reg delete \"{pd}\\Proxy\" /f",
        $"reg delete \"{pd}\\Proxy\" /v \"X\" /f",
        $"reg delete \"{pd}\\Proxy\" /va /f"
    };
    string[] warningsP =
    {
        "List syntax warning: line 2 also changes this key",
        "List syntax warning: line 1 also changes this key",
        "",
        "",
        ""
    };
    Run(listP, Array.Empty<string>(), false);
    for (int i = 0; i < listP.Length; i++)
    {
        string detail = Detail(listP[i]);
        Check(warningsP[i].Length > 0 ? detail.StartsWith(warningsP[i]) : !detail.Contains("List syntax warning"), "Details says " + detail + " for " + listP[i]);
    }
    object[] shownP = Rows().Cast<object>().Reverse().ToArray();
    Array pickedP = Array.CreateInstance(model, shownP.Length);
    Array.Copy(shownP, pickedP, shownP.Length);
    string copiedP = (string)viewModels.GetMethod("RegCommandsText")!.Invoke(null, new object[] { pickedP })!;
    Check(copiedP == string.Join(Environment.NewLine, listP), "Copy Reg Command copies each selected line as written in List.txt, in List.txt order: " + copiedP);

    string m = @"HKCU\Software\RegistryKeyCheckTest\M";
    using (RegistryKey key = Registry.CurrentUser.CreateSubKey(TestKey + @"\M\Keep"))
    {
        key.SetValue("Bar", "1");
    }
    string[] listM =
    {
        @"reg delete HKCU\Software\RegistryKeyCheckTest\M\Keep Me /f",
        $"reg delete \"{m}\\Keep\" /vv \"Bar\" /f",
        $"reg delete \"{m}\\Keep\" /f /v",
        $"reg add \"{m}\\Keep\" /v \"Bar\" /d \"2\" /f >nul 2>&1",
        $"reg add \"{m}\\Keep\" /v \"Glued\" /d \"3\" /f>nul",
        $"reg delete \"{m}\\Keep\" /va /v \"Bar\" /f",
        $"reg add \"{m}\\Keep\\\" /v \"Junk\" /d \"1\" /f"
    };
    List<(string Line, string Status, string Data, string Result)> rowsM = Run(listM, Array.Empty<string>(), true);
    Check(rowsM.Count == 2 && rowsM.All(r => (r.Line == listM[3] || r.Line == listM[4]) && r.Status == "True" && r.Result == "successful"), "Only the two well formed lines of M were read as reg lines and run: " + string.Join(" | ", rowsM.Select(r => r.Line + " " + r.Status + " " + r.Result)));
    Check(NonRegCount() == 5, "Five lines of M went to Non RegistryKey Commands: " + NonRegCount());
    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(TestKey + @"\M")!)
    {
        using RegistryKey? keep = key.OpenSubKey("Keep");
        Check(keep != null && (string?)keep.GetValue("Bar") == "2" && (string?)keep.GetValue("Glued") == "3", "M\\Keep kept Bar and got Bar = 2 and Glued = 3");
        Check(key.GetSubKeyNames().SequenceEqual(new[] { "Keep" }), "No other key was made under M: " + string.Join(", ", key.GetSubKeyNames()));
    }

    string[] listRoot = { @"reg delete HKCU\\ /f", "reg delete \"HKCU\\\\\" /f", @"reg delete HKCU\ /va /f", @"reg add HKCU\ /v RegistryKeyCheckTestValue /d foo /f" };
    Check(RunCmd(listRoot[3]) != 0, "reg.exe refuses " + listRoot[3]);
    Run(listRoot, Array.Empty<string>(), false);
    Check(!Rows().Cast<object>().Any() && NonRegCount() == listRoot.Length, "Every line with nothing or two backslashes after the base key went to Non RegistryKey Commands: " + NonRegCount());

    string z = @"HKCU\Software\RegistryKeyCheckTest\Z";
    using (RegistryKey key = Registry.CurrentUser.CreateSubKey(TestKey + @"\Z"))
    {
        key.SetValue("Keep", "1");
        key.CreateSubKey("Sub").Dispose();
    }
    void CheckZ(string when)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(TestKey + @"\Z");
        string values = key == null ? "no key" : string.Join(", ", key.GetValueNames());
        string subKeys = key == null ? "no key" : string.Join(", ", key.GetSubKeyNames());
        Check(values == "Keep" && (string?)key?.GetValue("Keep") == "1" && subKeys == "Sub", "Z kept only Keep and Sub " + when + ": " + values + " | " + subKeys);
    }
    string[] listZ =
    {
        $"reg delete \"{z}\" /t REG_SZ /f",
        $"reg delete \"{z}\" /v \"Keep\" /d \"x\" /f",
        $"reg delete \"{z}\\Sub\" /s \",\" /f",
        $"reg add \"{z}\" /v \"A\" /v \"B\" /d \"x\" /f",
        $"reg add \"{z}\" /v \"A\" /ve /d \"x\" /f",
        $"reg add \"{z}\" /v \"D\" /d \"1\" /d \"2\" /f",
        $"reg add \"{z}\" /v \"F\" /d \"x\" /f /f",
        $"reg add \"{z}\" /v \"View\" /d \"x\" /f /reg:32 /reg:64",
        $"reg delete \"{z}\" /va /va /f",
        $"reg add \"{z}\" /v \"Multi\" /t REG_MULTI_SZ /s \"#x\" /d \"a#xb\" /f",
        $@"reg add {z}\Two\\ /f",
        $"reg add \"{z}\" /v \"Neg\" /t REG_DWORD /d -1 /f",
        $"reg add \"{z}\" /v \"TwoEmpty\" /t REG_MULTI_SZ /d \"two\\0\\0strings\" /f"
    };
    foreach (string line in listZ)
    {
        Check(RunCmd(line) != 0, "reg.exe refuses " + line);
    }
    CheckZ("after reg.exe");
    List<(string Line, string Status, string Data, string Result)> rowsZ = Run(listZ, Array.Empty<string>(), true);
    Check(rowsZ.Count == 2 && rowsZ.All(r => r.Result == "Error") && NonRegCount() == listZ.Length - 2, "Only the Neg and TwoEmpty lines of Z were read as reg lines and both showed Error: " + string.Join(" | ", rowsZ.Select(r => r.Line + " " + r.Result)) + ", Non RegistryKey Commands: " + NonRegCount());
    CheckZ("after Execute Missing Commands");

    string[] listChain =
    {
        $"reg add \"{z}\" /v \"Chain\" /d \"1\" /f & reg delete \"{z}\" /v \"Keep\" /f",
        $"reg add \"{z}\" /v \"Chain\" /d \"1\" /f && reg delete \"{z}\" /v \"Keep\" /f",
        $"reg add \"{z}\" /v \"Chain\" /d \"1\" /f || reg delete \"{z}\" /v \"Keep\" /f",
        $"reg add \"{z}\" /v \"Chain\" /d \"1\" /f&reg delete \"{z}\" /v \"Keep\" /f",
        $"reg add \"{z}\" /v \"Keep\" /d \"1\" /f | find \"x\""
    };
    List<(string Line, string Status, string Data, string Result)> rowsChain = Run(listChain, Array.Empty<string>(), true);
    Check(rowsChain.Count == 1 && rowsChain[0].Line == listChain[4] && rowsChain[0].Status == "True" && NonRegCount() == listChain.Length - 1, "Lines that run a second command after &, && or || went to Non RegistryKey Commands, and the line piped into find was read: " + string.Join(" | ", rowsChain.Select(r => r.Line + " " + r.Status)) + ", Non RegistryKey Commands: " + NonRegCount());
    CheckZ("after lines that run a second command");

    string p = @"HKCU\Software\RegistryKeyCheckTest\P";
    string[] listGlued =
    {
        $"reg add \"{p}\" /v \"Url\" /d https://a.com/?x=1&y=2 /f",
        $"reg add \"{p}\" /v \"Quoted\" /d \"x\"&rem /f",
        $@"reg add {p}\A&B /f",
        $"reg add \"{p}\" /v \"Escaped\" /d a^&b /f",
        $"reg add \"{p}\" /v \"Redirect\" /d a>nul /f"
    };
    Check(RunCmd(listGlued[3]) == 0 && RunCmd(listGlued[4]) == 0, "reg.exe ran the lines with ^& and >nul");
    List<(string Line, string Status, string Data, string Result)> rowsGlued = Run(listGlued, Array.Empty<string>(), false);
    Check(rowsGlued.Count == 2 && rowsGlued.All(r => r.Status == "True") && NonRegCount() == 3, "Lines with & right against a word went to Non RegistryKey Commands, and ^& and >nul were read the way a batch file reads them: " + string.Join(" | ", rowsGlued.Select(r => r.Line + " " + r.Status + " " + r.Data)));

    string[] listBatchOnly =
    {
        $"reg add \"{p}\" /v \"Dp0\" /d \"%~dp0x.exe\" /f",
        $"reg add \"{p}\" /v \"Self\" /d \"%0\" /f",
        $"reg add \"{p}\" /v \"Cd\" /d \"%CD%\\x.exe\" /f",
        $"reg add \"{p}\" /v \"Date\" /d \"%DATE%\" /f",
        $"reg add \"{p}\" /v \"Part\" /d \"%TIME:~0,5%\" /f",
        $"reg add \"{p}\" /v \"Text\" /d \"%%~dp0\" /f",
        $"reg add \"{p}\" /v \"Logged\" /d \"1\" /f >>\"%~dp0install.log\" 2>&1"
    };
    Run(listBatchOnly, Array.Empty<string>(), false);
    Check(Rows().Cast<object>().Count() == 2 && NonRegCount() == 5 && Field(listBatchOnly[5], "ListValueData") == "%~dp0" && Field(listBatchOnly[6], "ListValueData") == "1", "Lines with %~dp0, %0, %CD%, %DATE% or %TIME:~0,5% in their data went to Non RegistryKey Commands, %%~dp0 was read as the text %~dp0, and %~dp0 in a log file name did not matter: " + NonRegCount());
    Environment.SetEnvironmentVariable("HIGHESTNUMANODENUMBER", "7");
    string numaLine = $"reg add \"{p}\" /v \"Numa\" /d \"%HIGHESTNUMANODENUMBER%\" /f";
    Run(new[] { numaLine }, Array.Empty<string>(), false);
    Environment.SetEnvironmentVariable("HIGHESTNUMANODENUMBER", null);
    Check(Field(numaLine, "ListValueData") == "7", "A variable named like one only a batch file has is read like any other variable when it is set: " + Field(numaLine, "ListValueData"));

    string sv = @"HKCU\Software\RegistryKeyCheckTest\SB";
    string[] listScriptVars =
    {
        "set \"RkcOne=First\"",
        "@set \"RkcTwo=Second\"",
        $"reg add \"{sv}\\%RkcOne%\" /v \"%RkcTwo%\" /d \"%RkcOne%_%RkcTwo%\" /f",
        "set \"RkcOne=Changed\"",
        $"reg add \"{sv}\" /v \"After\" /d \"%RkcOne%\" /f",
        "set \"RkcPath=C:\\Two Words\\App.exe\"",
        $"reg delete \"{sv}\\%RkcPath:\\=#%\" /f"
    };
    List<(string Line, string Status, string Data, string Result)> rowsScriptVars = Run(listScriptVars, Array.Empty<string>(), false);
    string firstSubKey = Field(listScriptVars[2], "ListSubKey");
    string firstValueName = Field(listScriptVars[2], "ListValueName");
    string firstValueData = Field(listScriptVars[2], "ListValueData");
    bool firstVars = firstSubKey == @"Software\RegistryKeyCheckTest\SB\First" && firstValueName == "Second" && firstValueData == "First_Second";
    Check(firstVars, "A set line fills its variable into the reg lines below it: " + firstSubKey + " | " + firstValueName + " | " + firstValueData);
    string afterData = Field(listScriptVars[4], "ListValueData");
    string swapSubKey = Field(listScriptVars[6], "ListSubKey");
    Check(afterData == "Changed" && swapSubKey == @"Software\RegistryKeyCheckTest\SB\C:#Two Words#App.exe", "A later set line changes the variable, and %NAME:old=new% with a set variable swaps text: " + afterData + " | " + swapSubKey);
    Check(rowsScriptVars.Count == 3 && NonRegCount() == listScriptVars.Length - 3, "set lines stay on Non RegistryKey Commands and only the reg lines are read: " + rowsScriptVars.Count + " | " + NonRegCount());

    string[] listScriptIf =
    {
        "if exist \"" + work + "\" set \"RkcExist=There\"",
        "if exist \"" + work + "\\\" set \"RkcSlash=Slash\"",
        "if not exist \"" + work + "\\NoSuchFolder\" set \"RkcMissing=Absent\"",
        "if not defined RkcDefault set \"RkcDefault=Fallback\"",
        "set \"RkcKept=Keep\"",
        "if not defined RkcKept set \"RkcKept=Other\"",
        "if defined RkcExist set \"RkcDefined=Yes\"",
        "if defined RkcNoSuchVar set \"RkcDefined=No\"",
        $"reg add \"{sv}\" /v \"Values\" /d \"%RkcExist%|%RkcSlash%|%RkcMissing%|%RkcDefault%|%RkcKept%|%RkcDefined%\" /f"
    };
    Run(listScriptIf, Array.Empty<string>(), false);
    Check(Field(listScriptIf[8], "ListValueData") == "There|Slash|Absent|Fallback|Keep|Yes", "if exist, if not exist, if defined and if not defined set their variables: " + Field(listScriptIf[8], "ListValueData"));

    string scriptsMasked = "RkcScriptMasked";
    Environment.SetEnvironmentVariable(scriptsMasked, "EnvValue");
    string[] listScriptMasked =
    {
        "set \"" + scriptsMasked + "=\"",
        $"reg add \"{sv}\" /v \"Masked\" /d \"a%{scriptsMasked}%b\" /f",
        "set \"RkcScriptNew=One\"",
        "set \"RkcScriptNew=\"",
        $"reg add \"{sv}\" /v \"Cleared\" /d \"a%RkcScriptNew%b\" /f"
    };
    Run(listScriptMasked, Array.Empty<string>(), false);
    Environment.SetEnvironmentVariable(scriptsMasked, null);
    string maskedData = Field(listScriptMasked[1], "ListValueData");
    string clearedData = Field(listScriptMasked[4], "ListValueData");
    Check(maskedData == "ab" && clearedData == "ab", "set NAME= clears a script variable and hides a variable of the same name from the environment: " + maskedData + " | " + clearedData);

    string docsExpected = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify);
    string steamRaw = Registry.GetValue(@"HKEY_CURRENT_USER\SOFTWARE\Valve\Steam", "SteamPath", string.Empty) as string ?? string.Empty;
    string steamExpected = steamRaw.Length > 0 ? steamRaw.Replace('/', '\\') : @"D:\Steam";
    string? userSid = WindowsIdentity.GetCurrent().User?.Value;
    string sidExpected = userSid != null && userSid.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase) ? userSid.Substring(9, userSid.LastIndexOf('-') - 9) : string.Empty;
    string[] listScriptPreamble =
    {
        "@for /f \"delims=\" %%A in ('powershell -NoProfile -Command ^",
        " \"'RkcDocs='+[Environment]::GetFolderPath('MyDocuments','DoNotVerify');\" ^",
        " \"'RkcSteam='+([string]$r::GetValue('HKEY_CURRENT_USER\\SOFTWARE\\Valve\\Steam','SteamPath','')).Replace('/','\\');\" ^",
        " \"if(([Security.Principal.WindowsPrincipal]$u).IsInRole(544) -and $u.User -match 'S-1-5-21-(.+)-'){'RkcSid='+$Matches[1]}\") do @set \"%%A\"",
        "if not defined RkcSteam set \"RkcSteam=D:\\Steam\"",
        "if not defined RkcSid set \"RkcSid=NoSid\"",
        $"reg add \"{sv}\" /v \"Preamble\" /d \"%RkcDocs%|%RkcSteam%|%RkcSid%\" /f"
    };
    Run(listScriptPreamble, Array.Empty<string>(), false);
    string preambleExpected = docsExpected + "|" + steamExpected + "|" + (sidExpected.Length > 0 ? sidExpected : "NoSid");
    Check(Field(listScriptPreamble[6], "ListValueData") == preambleExpected, "The PowerShell preamble fills its variables from this Windows account and machine: " + Field(listScriptPreamble[6], "ListValueData") + " | expected " + preambleExpected);

    string sd = @"HKCU\Software\RegistryKeyCheckTest\SD";
    string[] listSD =
    {
        $"reg add \"{sd}\" /v \"Same\" /t REG_SZ /d \"x\" /f",
        $"reg add \"{sd}\" /v \"same\" /d \"x\" /f",
        $"reg add \"{sd}\" /v \"Num\" /t REG_DWORD /d 0xa /f",
        $"reg add \"{sd}\" /v \"Num\" /t reg_dword /d 10 /f",
        $"reg add \"{sd}\" /v \"Case\" /d \"x\" /f",
        $"reg add \"{sd}\" /v \"Case\" /d \"X\" /f",
        $"reg add \"{sd}\" /v \"Kind\" /t REG_SZ /d \"1\" /f",
        $"reg add \"{sd}\" /v \"Kind\" /t REG_DWORD /d \"1\" /f"
    };
    string[] warningsSD =
    {
        "",
        "",
        "",
        "",
        "List syntax warning: line 6 also changes this value",
        "List syntax warning: line 5 also changes this value",
        "List syntax warning: line 8 also changes this value",
        "List syntax warning: line 7 also changes this value"
    };
    Run(listSD, Array.Empty<string>(), false);
    for (int i = 0; i < listSD.Length; i++)
    {
        string detail = Detail(listSD[i]);
        Check(warningsSD[i].Length > 0 ? detail.StartsWith(warningsSD[i]) : !detail.Contains("List syntax warning"), "Details says " + detail + " for " + listSD[i]);
    }

    string w = @"HKCU\Software\RegistryKeyCheckTest\W";
    string[] listW =
    {
        $"reg add \"{w}\" /v \"A\" /d \"1\" /f",
        $"reg add \"{w}\" /v \"a\" /d \"2\" /f",
        $"reg add \"{w}\" /v \"B\" /d \"1\" /f",
        $"reg delete \"{w}\\Two\" /f",
        $"reg add \"{w}\\Two\\Sub\" /v \"C\" /d \"1\" /f",
        $"reg delete \"{w}\\Three\" /va /f",
        $"reg add \"{w}\\Three\" /v \"D\" /d \"1\" /f",
        $"reg add \"{w}\\Three\\Child\" /v \"E\" /d \"1\" /f",
        "reg add \"HKEY_CURRENT_USER\\Software\\RegistryKeyCheckTest\\W\\Four\" /v \"F\" /d \"1\" /f",
        "reg add \"HKCU\\Software\\RegistryKeyCheckTest\\W\\Four\" /v \"F\" /d \"2\" /f",
        $"reg add \"{w}\\Five\" /v \"G\" /d \"1\" /f",
        $"reg delete \"{w}\\Five\" /f",
        $"reg add \"{w}\\Six\" /v \"H\" /d \"1\" /f",
        $"reg delete \"{w}\\Six\" /v \"H\" /f",
        $"reg delete \"{w}\\Seven\" /v \"I\" /f",
        $"reg add \"{w}\\Seven\" /v \"I\" /d \"1\" /f",
        $"reg add \"{w}\\Seven\" /v \"I\" /d \"2\" /f"
    };
    string[] warningsW =
    {
        "List syntax warning: line 2 also changes this value",
        "List syntax warning: line 1 also changes this value",
        "",
        "",
        "",
        "",
        "",
        "",
        "List syntax warning: line 10 also changes this value",
        "List syntax warning: line 9 also changes this value",
        "List syntax warning: line 12 also changes this key",
        "List syntax warning: line 11 also changes this key",
        "List syntax warning: line 14 also changes this value",
        "List syntax warning: line 13 also changes this value",
        "",
        "List syntax warning: line 17 also changes this value",
        "List syntax warning: line 16 also changes this value"
    };
    Run(listW, Array.Empty<string>(), false);
    for (int i = 0; i < listW.Length; i++)
    {
        string detail = Detail(listW[i]);
        Check(warningsW[i].Length > 0 ? detail.StartsWith(warningsW[i]) : !detail.Contains("List syntax warning"), "Details says " + detail + " for " + listW[i]);
    }
    Run(listW, new[] { listW[1] }, false);
    Check(!Detail(listW[0]).Contains("List syntax warning"), "Ignoring line 2 clears the warning of line 1: " + Detail(listW[0]));
    Check(Detail(listW[1]) == "On the Ignore List", "Details says " + Detail(listW[1]) + " for an ignored line");

    string r = @"HKCU\Software\RegistryKeyCheckTest\R";
    string rv = @"HKCU\Software\RegistryKeyCheckTest\RV";
    void SeedReset(bool extra)
    {
        Registry.CurrentUser.DeleteSubKeyTree(TestKey + @"\R", false);
        Registry.CurrentUser.DeleteSubKeyTree(TestKey + @"\RV", false);
        using RegistryKey seed = Registry.CurrentUser.CreateSubKey(TestKey + @"\R");
        seed.SetValue("A", "old");
        using RegistryKey va = Registry.CurrentUser.CreateSubKey(TestKey + @"\RV");
        va.SetValue("X", "old");
        va.CreateSubKey("Keep").Dispose();
        if (extra)
        {
            seed.SetValue("C", "extra");
            seed.CreateSubKey("Old").Dispose();
            va.SetValue("Y", "extra");
        }
    }
    string[] listR =
    {
        $"reg delete \"{r}\" /f",
        $"reg add \"{r}\" /v \"A\" /d \"new\" /f",
        $"reg add \"{r}\\Sub\" /v \"B\" /d \"2\" /f",
        $"reg delete \"{rv}\" /va /f",
        $"reg add \"{rv}\" /v \"X\" /d \"new\" /f"
    };
    SeedReset(true);
    Run(listR, Array.Empty<string>(), false);
    Check(listR.All(line => !Detail(line).Contains("List syntax warning")), "Lines written after a reg delete that resets their key have no List syntax warning: " + string.Join(" | ", listR.Select(Detail)));
    Check(Detail(listR[0]) == "Key has values or subkeys that no later line writes" && Detail(listR[3]) == "Key has values that no later line writes", "Details says " + Detail(listR[0]) + " and " + Detail(listR[3]) + " for keys that hold more than the later lines write");
    List<(string Line, string Status, string Data, string Result)> rowsR = Run(listR, Array.Empty<string>(), true);
    Check(rowsR.All(row => row.Status == "True"), "Resetting keys and writing them again leaves every line True: " + string.Join(" | ", rowsR.Select(row => row.Status + " " + row.Line)));
    using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(TestKey + @"\R"))
    using (RegistryKey? sub = Registry.CurrentUser.OpenSubKey(TestKey + @"\R\Sub"))
    using (RegistryKey? va = Registry.CurrentUser.OpenSubKey(TestKey + @"\RV"))
    {
        Check((string?)key?.GetValue("A") == "new" && key?.GetValue("C") == null && key?.OpenSubKey("Old") == null && (string?)sub?.GetValue("B") == "2", "reg delete reset the key and the later lines wrote it again");
        Check((string?)va?.GetValue("X") == "new" && va?.GetValue("Y") == null && va?.OpenSubKey("Keep") != null, "reg delete /va reset the values, kept the subkey, and the later line wrote X again");
    }
    rowsR = Run(listR, Array.Empty<string>(), true);
    Check(rowsR.All(row => row.Status == "True" && row.Result.Length == 0), "Running Execute Missing Commands again changes nothing: " + string.Join(" | ", rowsR.Select(row => row.Status + " " + row.Result + " " + row.Line)));
    Check(Detail(listR[0]) == "Compliant" && Detail(listR[3]) == "Compliant", "Details says " + Detail(listR[0]) + " and " + Detail(listR[3]) + " for the reset lines");
    SeedReset(false);
    rowsR = Run(listR, Array.Empty<string>(), true);
    Check(rowsR[0].Result.Length == 0 && rowsR[1].Result == "successful" && rowsR.All(row => row.Status == "True"), "A key holding only what the later lines write is not reset again: " + string.Join(" | ", rowsR.Select(row => row.Status + " " + row.Result + " " + row.Line)));

    string o = @"HKCU\Software\RegistryKeyCheckTest\O";
    void SeedO()
    {
        Registry.CurrentUser.DeleteSubKeyTree(TestKey + @"\O", false);
        using RegistryKey seed = Registry.CurrentUser.CreateSubKey(TestKey + @"\O");
        seed.SetValue("B", "2");
    }
    string StateO()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(TestKey + @"\O");
        return key == null ? "no key" : string.Join(", ", key.GetValueNames().OrderBy(name => name).Select(name => name + "=" + key.GetValue(name))) + " | " + string.Join(", ", key.GetSubKeyNames().OrderBy(name => name));
    }
    string[] listO =
    {
        $"reg add \"{o}\" /v \"A\" /d \"1\" /f",
        $"reg delete \"{o}\" /v \"A\" /f",
        $"reg add \"{o}\" /v \"B\" /d \"1\" /f",
        $"reg add \"{o}\" /v \"B\" /d \"2\" /f",
        $"reg add \"{o}\\Gone\" /v \"C\" /d \"1\" /f",
        $"reg delete \"{o}\\Gone\" /f"
    };
    SeedO();
    foreach (string line in listO)
    {
        Check(RunCmd(line) == 0, "reg.exe ran " + line);
    }
    string batchO = StateO();
    SeedO();
    List<(string Line, string Status, string Data, string Result)> rowsO = Run(listO, Array.Empty<string>(), true);
    Check(StateO() == batchO, "Execute Missing Commands left O the same as running its lines one by one in a batch file: " + StateO() + " against " + batchO);
    Check(rowsO[1].Status == "True" && rowsO[3].Status == "True" && rowsO[5].Status == "True", "The last line that changes each value or key is True after Execute Missing Commands: " + string.Join(" | ", rowsO.Select(r => r.Status + " " + r.Result + " " + r.Line)));

    string lastIgnored = $"reg add \"{w}\" /v \"Last\" /d \"1\" /f";
    Run(new[] { lastIgnored }, new[] { lastIgnored }, false);
    viewModels.GetMethod("RemoveFromIgnoreList")!.Invoke(null, new[] { Rows() });
    Check(!File.Exists(Path.Combine(work, "Ignore.txt")), "Removing the last line from the Ignore List left no empty Ignore.txt");

    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    Encoding ansi = Encoding.GetEncoding(0);
    string n = @"HKCU\Software\RegistryKeyCheckTest\N";
    Directory.SetCurrentDirectory(work);
    File.WriteAllLines(Path.Combine(work, "List.txt"), new[] { $"reg add \"{n}\" /v \"M\u00fczik\" /d \"\u00dc\" /f" }, ansi);
    File.WriteAllLines(Path.Combine(work, "Ignore.txt"), new[] { "M\u00fczik typed by hand" }, ansi);
    viewModels.GetMethod("ReadListFile")!.Invoke(null, null);
    viewModels.GetMethod("QueryFromRegEdit")!.Invoke(null, null);
    viewModels.GetMethod("ExecuteMissingCommands")!.Invoke(null, null);
    using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(TestKey + @"\N"))
    {
        Check((string?)key?.GetValue("M\u00fczik") == "\u00dc", "List.txt saved in code page " + ansi.CodePage + " wrote the value with its letters intact");
    }
    viewModels.GetMethod("AddToIgnoreList")!.Invoke(null, new object[] { Array.CreateInstance(model, 0) });
    string ignoreBack = File.ReadAllText(Path.Combine(work, "Ignore.txt"), new UTF8Encoding(false, true));
    Check(ignoreBack.Contains("M\u00fczik typed by hand"), "Ignore.txt saved in code page " + ansi.CodePage + " kept its letters after Add to Ignore List");
}
finally
{
    CleanUp();
}
string log = Path.Combine(work, "Log.txt");
if (failures > 0 && File.Exists(log))
{
    Console.WriteLine(File.ReadAllText(log));
}
Console.WriteLine(failures == 0 ? "All registry tests passed" : failures + " registry tests failed");
return failures == 0 ? 0 : 1;
