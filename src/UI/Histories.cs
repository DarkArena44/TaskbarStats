namespace TaskbarStats.UI;

public sealed class Histories
{
    public readonly History Cpu = [], Ram = [], DiskRead = [], DiskWrite = [], Upload = [], Download = [], Gpu = [], GpuMemory = [];

    public void Push(Snapshot s)
    {
        Cpu.Push(s.Cpu.Total);
        Ram.Push(s.Ram.UsedPercent);
        DiskRead.Push(s.Disk.ReadRate);
        DiskWrite.Push(s.Disk.WriteRate);
        Upload.Push(s.Net.UploadRate);
        Download.Push(s.Net.DownloadRate);
        Gpu.Push(s.Gpu.Load);
        GpuMemory.Push(s.Gpu.MemoryPercent);
    }
}
