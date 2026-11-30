using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using CoWorkly.Services;

if (args.Length != 1) throw new ArgumentException("Expected output JSON path");
var folder = Directory.CreateTempSubdirectory("cw-pz04-").FullName;
try
{
    var seats = Enumerable.Range(0, 32000).Select(i => new RoomSeatSnapshot(i+1, $"A,{i+1}", (RoomSeatState)(i%3))).ToArray();
    var target = Path.Combine(folder, "snapshot.csv");
    RoomSnapshotExporter.Write(target, seats);
    var csv = File.ReadAllBytes(target);
    var blocks = Enumerable.Range(0,2048).Select(i => csv.AsSpan(i*191 % (csv.Length-32768),32768).ToArray()).ToArray();
    var hashes = blocks.Select(b => SHA256.HashData(b)).ToArray();
    var paths = Enumerable.Range(0,32).Select(i => Path.Combine(folder,$"{i}.csv")).ToArray();
    foreach (var path in paths) File.WriteAllBytes(path,csv);
    var counts = seats.GroupBy(s=>s.Status).OrderBy(g=>g.Key).Select(g=>g.Count()).ToArray();
    var samples = new List<object>();
    int logical = Environment.ProcessorCount;
    var cpu = new[]{0,1,2,4,logical}.Distinct().ToArray();
    void Measure(string group, int[] variants, Func<int,Action> operation, int repeats=7)
    {
        for(int round=-2; round<repeats; round++)
        for(int j=0;j<variants.Length;j++)
        {
            int variant=variants[(j+round+2)%variants.Length];
            var timer=Stopwatch.StartNew();
            var verify=operation(variant);
            timer.Stop();
            verify();
            if(round>=0) samples.Add(new {group,variant,round,ms=timer.Elapsed.TotalMilliseconds});
        }
    }
    Measure("cpu",cpu,p=>{
        var result=new byte[blocks.Length][];
        void Compute(int i) => result[i]=SHA256.HashData(blocks[i]);
        if(p==0) for(int i=0;i<blocks.Length;i++) Compute(i);
        else Parallel.For(0,blocks.Length,new ParallelOptions{MaxDegreeOfParallelism=p},Compute);
        return ()=> {for(int i=0;i<result.Length;i++) if(!result[i].SequenceEqual(hashes[i])) throw new Exception("hash mismatch");};
    });
    Measure("io",[0,1,4,8],k=>{
        var result=new byte[paths.Length][];
        if(k==0) for(int i=0;i<paths.Length;i++) result[i]=File.ReadAllBytes(paths[i]);
        else Parallel.ForEachAsync(Enumerable.Range(0,paths.Length),new ParallelOptions{MaxDegreeOfParallelism=k},
            async (i,ct)=>result[i]=await File.ReadAllBytesAsync(paths[i],ct)).GetAwaiter().GetResult();
        return ()=> {if(result.Any(b=>!b.AsSpan().SequenceEqual(csv))) throw new Exception("CSV mismatch");};
    });
    var failures=new int[3]; var examples=new int[3][];
    var visits=new int[3];
    Measure("race",[0,1,2],mode=>{
        int[] totals=new int[3];
        Parallel.For(0,4,worker=>{
            int[] local=new int[3];
            for(int i=worker;i<seats.Length;i+=4){
                var status=(int)seats[i].Status;
                if(mode==0){var before=totals[status]; Thread.SpinWait(10); totals[status]=before+1;}
                else if(mode==1) Interlocked.Increment(ref totals[status]);
                else local[status]++;
            }
            if(mode==2) for(int s=0;s<3;s++) Interlocked.Add(ref totals[s],local[s]);
        });
        return ()=> {bool valid=totals.SequenceEqual(counts);
            if(visits[mode]++>=2){if(!valid) failures[mode]++; examples[mode]??=totals;}
            if(mode!=0 && !valid) throw new Exception("invariant failed");};
    },100);
    Measure("export",[1024,16384],buffer=>{
        RoomSnapshotExporter.WriteWithBuffer(target,seats,buffer);
        return ()=> {if(!File.ReadAllBytes(target).AsSpan().SequenceEqual(csv)) throw new Exception("export mismatch");};
    });
    File.WriteAllText(args[0],JsonSerializer.Serialize(new {logical,os=Environment.OSVersion.ToString(),runtime=Environment.Version.ToString(),cpu=Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER"),timestamp=DateTimeOffset.Now, bytes=csv.Length,counts,failures,examples,samples},new JsonSerializerOptions{WriteIndented=true}));
}
finally {Directory.Delete(folder,true);}
