namespace NeuralProbe;

internal sealed unsafe partial class Accelerator
{
    // Fixed topology, NHWC. Keep all large operands pinned through compilation.
    internal sealed class FeatureGraph : IDisposable
    {
        internal const int W = 640, H = 384, X = 96, Y = 88;
        readonly record struct Map(uint Id, int Width, int Height, int Channels);
        readonly List<float[]> constants = [];
        readonly List<int> ops = [];
        nint model, compilation;
        uint next;
        internal readonly float[] Input;
        internal readonly float[][] Results;
        internal readonly float[] Head;
        internal readonly bool XFeat;

        static float[] Buffer(int size) => GC.AllocateArray<float>(size, pinned: true);
        static float[] Read(BinaryReader reader, int size)
        {
            var a = Buffer(size);
            reader.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan()));
            return a;
        }

        uint OperandId(int type, params int[] dims)
        {
            var shape = Array.ConvertAll(dims, n => checked((uint)n));
            fixed (uint* p = shape)
                Check(ANeuralNetworksModel_addOperand(model, new Operand {
                    Type = type, Rank = (uint)dims.Length, Dims = p }));
            return next++;
        }
        uint Scalar(int i, bool boolean = false)
        {
            uint id = OperandId(boolean ? 6 : 1);
            Check(ANeuralNetworksModel_setOperandValue(model, (int)id, &i, boolean ? 1u : 4u));
            return id;
        }
        uint Constant(BinaryReader reader, params int[] dims)
        {
            uint id = OperandId(3, dims);
            float[] data = Read(reader, dims.Aggregate(1, (a,b) => checked(a*b)));
            constants.Add(data);
            fixed (float* p = data)
                Check(ANeuralNetworksModel_setOperandValue(model, (int)id, p, (nuint)data.Length * 4));
            return id;
        }
        Map Tensor(int w, int h, int c) => new(OperandId(3, 1, h, w, c), w, h, c);
        Map Op(int op, Map output, params uint[] args)
        {
            uint id = output.Id;
            fixed (uint* p = args) Check(ANeuralNetworksModel_addOperation(model, op, (uint)args.Length, p, 1, &id));
            ops.Add(op);
            return output;
        }
        Map Pool(Map a, int n, bool average = false)
        {
            uint z = Scalar(0), k = Scalar(n);
            return Op(average ? 1 : 17, Tensor(a.Width/n, a.Height/n, a.Channels), a.Id,z,z,z,z,k,k,k,k,z);
        }
        Map Add(Map a, Map b, bool relu = false) =>
            Op(0, Tensor(a.Width,a.Height,a.Channels), a.Id, b.Id, Scalar(relu ? 1 : 0));
        Map Resize(Map a, Map like) =>
            Op(23, Tensor(like.Width, like.Height, a.Channels), a.Id, Scalar(like.Width), Scalar(like.Height),
                Scalar(0,true), Scalar(0,true), Scalar(1,true));

        internal FeatureGraph(Device device, BinaryReader reader, bool xfeat)
        {
            XFeat = xfeat;
            nint d = device.Handle;
            Check(ANeuralNetworksModel_create(out model));
            try
            {
                Map Conv(Map a, int stride = 1, bool relu = true)
                {
                    int c = reader.ReadInt32(), from = reader.ReadInt32(), k = reader.ReadInt32();
                    if (reader.ReadInt32() != k || c is < 1 or > 128 || from != a.Channels ||
                        (stride == 8 ? k != 8 : k is not (1 or 3))) throw new InvalidDataException("Kernel");
                    uint w = Constant(reader,c,k,k,from), b = Constant(reader,c);
                    uint p = Scalar(k == 3 ? 1 : 0), s = Scalar(stride);
                    return Op(3, Tensor(a.Width/stride,a.Height/stride,c), a.Id,w,b,p,p,p,p,s,s,Scalar(relu ? 1 : 0));
                }
                Map input = Tensor(W,H,xfeat ? 1 : 3);
                Input = Buffer(W*H*input.Channels);
                Map[] result;
                if (xfeat)
                {
                    var skip = Conv(Pool(input,4,true),relu:false);
                    var x1 = Conv(Conv(Conv(Conv(input),2)),2);
                    var x2 = Conv(Conv(Add(x1,skip)));
                    var x3 = Conv(Conv(Conv(x2,2)));
                    var x4 = Conv(Conv(Conv(x3,2)));
                    var x5 = Conv(Conv(Conv(Conv(x4,2))));
                    var fusion = Add(Add(x3,Resize(x4,x3)),Resize(x5,x3));
                    var descriptors = Conv(Conv(Conv(fusion)),relu:false);
                    var heat = Conv(Conv(Conv(descriptors)),relu:false);
                    var logits = Conv(Conv(Conv(Conv(input,8))),relu:false);
                    result = [descriptors,heat,logits];
                    Head = [];
                }
                else
                {
                    // Evaluate the final linear 1x1 projection sparsely on the CPU.
                    result = new Map[4];
                    var x = Conv(Conv(input));
                    result[0] = Conv(x);
                    for (int i=1;i<4;i++)
                    {
                        var pool = Pool(x,i==1 ? 2 : 4);
                        var skip = Conv(pool,relu:false);
                        x = Add(Conv(Conv(pool),relu:false),skip,true);
                        result[i] = Conv(x);
                    }
                    Head = Read(reader,65*64);
                }
                Results = result.Select(m => Buffer(m.Width*m.Height*m.Channels)).ToArray();
                uint first = input.Id;
                var ids = result.Select(m => m.Id).ToArray();
                fixed (uint* ptr = ids)
                    Check(ANeuralNetworksModel_identifyInputsAndOutputs(model,1,&first,(uint)ids.Length,ptr));
                if (device.Type != 2) Check(ANeuralNetworksModel_relaxComputationFloat32toFloat16(model,1));
                Check(ANeuralNetworksModel_finish(model));
                byte* ok = stackalloc byte[ops.Count];
                Check(ANeuralNetworksModel_getSupportedOperationsForDevices(model,&d,1,ok));
                for (int i=0;i<ops.Count;i++)
                    if (ok[i] == 0) throw new NotSupportedException($"Unsupported op {ops[i]} at {i}");
                Check(ANeuralNetworksCompilation_createForDevices(model,&d,1,out compilation));
                Check(ANeuralNetworksCompilation_setPreference(compilation,1));
                Check(ANeuralNetworksCompilation_finish(compilation));
            }
            catch { Dispose(); throw; }
        }

        internal double Compute()
        {
            Check(ANeuralNetworksExecution_create(compilation,out var e));
            try
            {
                bool timing = ANeuralNetworksExecution_setMeasureTiming(e,1) == 0;
                fixed (float* p = Input)
                    Check(ANeuralNetworksExecution_setInput(e,0,null,p,(nuint)Input.Length*4));
                for (int i=0;i<Results.Length;i++)
                    fixed (float* p = Results[i])
                        Check(ANeuralNetworksExecution_setOutput(e,i,null,p,(nuint)Results[i].Length*4));
                Check(ANeuralNetworksExecution_compute(e));
                return timing && ANeuralNetworksExecution_getDuration(e,0,out var ns)==0 &&
                    ns != ulong.MaxValue ? ns/1e6 : double.NaN;
            }
            finally { ANeuralNetworksExecution_free(e); GC.KeepAlive(this); }
        }

        public void Dispose()
        {
            if (compilation != 0) ANeuralNetworksCompilation_free(compilation);
            if (model != 0) ANeuralNetworksModel_free(model);
            model = compilation = 0;
        }
    }
}
