using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

class Setup {
    static string InstallAt(string folder) {
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,"WaterTracker.exe");
        string staged=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
        try {
            using(var payload=Assembly.GetExecutingAssembly().GetManifestResourceStream("WaterTracker.exe"))
            using(var output=File.Create(staged)) { payload.CopyTo(output); output.Flush(true); }
            if(File.Exists(path)) File.Replace(staged,path,null);
            else File.Move(staged,path);
            return path;
        } finally { if(File.Exists(staged)) File.Delete(staged); }
    }

    [STAThread] static void Main(string[] args) {
        if(args.Length==2 && args[0]=="--verify-package") { InstallAt(args[1]); return; }
        Application.EnableVisualStyles();
        if(MessageBox.Show("安装 WaterMelon，并在开始菜单创建快捷方式？","WaterMelon 安装程序",
            MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK) return;
        try {
            using(var running=Mutex.OpenExisting(@"Local\WaterTracker.Desktop")) {
                MessageBox.Show("请先在右下角托盘退出喝水记录，再运行安装程序。","WaterMelon 安装程序");
                return;
            }
        } catch(WaitHandleCannotBeOpenedException) { }
        try {
            var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","WaterTracker");
            var executable=InstallAt(folder);
            var message="安装完成。在开始菜单搜索 WaterMelon，或现在打开 WaterMelon？";
            try {
                var programs=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                Directory.CreateDirectory(programs);
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic shortcut=shell.CreateShortcut(Path.Combine(programs,"WaterMelon.lnk"));
                shortcut.TargetPath=executable;
                shortcut.WorkingDirectory=folder;
                shortcut.Description="记录饮水、查看趋势和设置循环提醒";
                shortcut.Save();
            } catch(Exception) {
                message="安装完成。开始菜单快捷方式创建失败，可直接打开以下文件：\n"+executable+"\n\n现在打开 WaterMelon？";
            }
            if(MessageBox.Show(message,"WaterMelon 安装程序",
                MessageBoxButtons.YesNo,MessageBoxIcon.Information)==DialogResult.Yes) {
                try { Process.Start(executable); }
                catch(Exception error) { MessageBox.Show("已安装，启动失败。\n"+executable+"\n"+error.Message,"喝水记录"); }
            }
        } catch(Exception error) {
            MessageBox.Show("安装失败。\n"+error.Message,"WaterMelon 安装程序",MessageBoxButtons.OK,MessageBoxIcon.Error);
            Environment.ExitCode=1;
        }
    }
}

