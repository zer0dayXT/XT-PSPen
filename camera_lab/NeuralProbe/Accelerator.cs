using System.Runtime.InteropServices;
namespace NeuralProbe;

// Deliberately target one physical NNAPI device. No default partitioning,
// no CPU reference fallback, no private vendor libraries.
internal sealed unsafe partial class Accelerator : IDisposable
{
    const string Lib = "libneuralnetworks.so";
    [StructLayout(LayoutKind.Sequential)]
    struct Operand { public int Type; public uint Rank; public uint* Dims; public float Scale; public int Zero; }
    [DllImport(Lib)] static extern int ANeuralNetworks_getDeviceCount(out uint count);
    [DllImport(Lib)] static extern int ANeuralNetworks_getDevice(uint i, out nint device);
    [DllImport(Lib)] static extern int ANeuralNetworksDevice_getName(nint device, out nint name);
    [DllImport(Lib)] static extern int ANeuralNetworksDevice_getType(nint device, out int type);
    [DllImport(Lib)] static extern int ANeuralNetworksDevice_getFeatureLevel(nint device, out long level);
    [DllImport(Lib)] static extern int ANeuralNetworksModel_create(out nint model);
    [DllImport(Lib)] static extern int ANeuralNetworksModel_addOperand(nint m, in Operand op);
    [DllImport(Lib)] static extern int ANeuralNetworksModel_setOperandValue(nint m, int i, void* value, nuint bytes);
    [DllImport(Lib)] static extern int ANeuralNetworksModel_addOperation(nint m, int op, uint n, uint* ins, uint k, uint* outs);
    [DllImport(Lib)] static extern int ANeuralNetworksModel_identifyInputsAndOutputs(nint m, uint n, uint* ins, uint k, uint* outs);
    [DllImport(Lib)] static extern int ANeuralNetworksModel_relaxComputationFloat32toFloat16(nint m, byte enabled);
    [DllImport(Lib)] static extern int ANeuralNetworksModel_finish(nint m);
    [DllImport(Lib)] static extern int ANeuralNetworksModel_getSupportedOperationsForDevices(nint m, nint* devices, uint count, byte* supported);
    [DllImport(Lib)] static extern int ANeuralNetworksCompilation_createForDevices(nint m, nint* devices, uint count, out nint compilation);
    [DllImport(Lib)] static extern int ANeuralNetworksCompilation_setPreference(nint c, int preference);
    [DllImport(Lib)] static extern int ANeuralNetworksCompilation_finish(nint c);
    [DllImport(Lib)] static extern int ANeuralNetworksExecution_create(nint c, out nint e);
    [DllImport(Lib)] static extern int ANeuralNetworksExecution_setMeasureTiming(nint e, byte timing);
    [DllImport(Lib)] static extern int ANeuralNetworksExecution_setInput(nint e, int i, void* type, void* data, nuint bytes);
    [DllImport(Lib)] static extern int ANeuralNetworksExecution_setOutput(nint e, int i, void* type, void* data, nuint bytes);
    [DllImport(Lib)] static extern int ANeuralNetworksExecution_compute(nint e);
    [DllImport(Lib)] static extern int ANeuralNetworksExecution_getDuration(nint e, int code, out ulong ns);
    [DllImport(Lib)] static extern void ANeuralNetworksExecution_free(nint e);
    [DllImport(Lib)] static extern void ANeuralNetworksCompilation_free(nint c);
    [DllImport(Lib)] static extern void ANeuralNetworksModel_free(nint m);

    nint model, compilation;
    readonly int inputs, outputs;
    internal record Device(nint Handle, string Name, int Type, long Level);
    internal static List<Device> Devices()
    {
        Check(ANeuralNetworks_getDeviceCount(out uint n));
        var devices = new List<Device>();
        for (uint i = 0; i < n; i++)
        {
            Check(ANeuralNetworks_getDevice(i, out var d));
            Check(ANeuralNetworksDevice_getName(d, out var name));
            Check(ANeuralNetworksDevice_getType(d, out var type));
            Check(ANeuralNetworksDevice_getFeatureLevel(d, out var level));
            devices.Add(new(d, Marshal.PtrToStringUTF8(name)!, type, level));
        }
        return devices;
    }

    static void Check(int status, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(status))] string? call = null)
    {
        if (status != 0) throw new InvalidOperationException($"{call} failed ({status})");
    }

    internal Accelerator(Device device, int batch, int width, params (float[] Weights, float[] Bias)[] layers)
    {
        nint d = device.Handle;
        inputs = batch * width;
        Check(ANeuralNetworksModel_create(out model));
        try
        {
            uint index = 0;
            uint Add(params int[] dims)
            {
                var shape = Array.ConvertAll(dims, n => checked((uint)n));
                fixed (uint* p = shape)
                    Check(ANeuralNetworksModel_addOperand(model, new Operand {
                        Type = dims.Length == 0 ? 1 : 3, Rank = (uint)dims.Length, Dims = p }));
                return index++;
            }
            uint Value(float[] data, params int[] dims)
            {
                uint row = Add(dims);
                fixed (float* p = data)
                    Check(ANeuralNetworksModel_setOperandValue(model, (int)row, p, (nuint)data.Length * 4));
                return row;
            }
            uint input = Add(batch, width), last = input;
            uint* ins = stackalloc uint[4];
            for (int i = 0; i < layers.Length; i++)
            {
                var (weights,bias) = layers[i];
                if (weights.Length != width * bias.Length) throw new ArgumentException("Weight shape");
                ins[0] = last;
                ins[1] = Value(weights, bias.Length, width);
                ins[2] = Value(bias, bias.Length);
                ins[3] = Add();
                int relu = i == layers.Length - 1 ? 0 : 1;
                Check(ANeuralNetworksModel_setOperandValue(model, (int)ins[3], &relu, 4));
                width = bias.Length;
                last = Add(batch, width);
                Check(ANeuralNetworksModel_addOperation(model, 9, 4, ins, 1, &last)); // FULLY_CONNECTED
            }
            outputs = batch * width;
            Check(ANeuralNetworksModel_identifyInputsAndOutputs(model, 1, &input, 1, &last));
            Check(ANeuralNetworksModel_relaxComputationFloat32toFloat16(model, 1));
            Check(ANeuralNetworksModel_finish(model));
            byte* ok = stackalloc byte[layers.Length];
            Check(ANeuralNetworksModel_getSupportedOperationsForDevices(model, &d, 1, ok));
            for (int i = 0; i < layers.Length; i++)
                if (ok[i] == 0) throw new NotSupportedException($"Unsupported dense layer {i}");
            Check(ANeuralNetworksCompilation_createForDevices(model, &d, 1, out compilation));
            Check(ANeuralNetworksCompilation_setPreference(compilation, 1)); // FAST_SINGLE_ANSWER
            Check(ANeuralNetworksCompilation_finish(compilation));
        }
        catch { Dispose(); throw; }
    }

    internal double Run(float[] input, float[] output)
    {
        if (input.Length != inputs || output.Length != outputs) throw new ArgumentException("Tensor shape");
        Check(ANeuralNetworksExecution_create(compilation, out var e));
        try
        {
            bool timed = ANeuralNetworksExecution_setMeasureTiming(e, 1) == 0;
            fixed (float* src = input, dst = output)
            {
                Check(ANeuralNetworksExecution_setInput(e, 0, null, src, (nuint)inputs * 4));
                Check(ANeuralNetworksExecution_setOutput(e, 0, null, dst, (nuint)outputs * 4));
                Check(ANeuralNetworksExecution_compute(e));
            }
            return timed && ANeuralNetworksExecution_getDuration(e, 0, out var ns) == 0 &&
                ns != ulong.MaxValue ? ns / 1e6 : double.NaN;
        }
        finally { ANeuralNetworksExecution_free(e); }
    }

    public void Dispose()
    {
        if (compilation != 0) ANeuralNetworksCompilation_free(compilation);
        if (model != 0) ANeuralNetworksModel_free(model);
        compilation = model = 0;
    }
}
