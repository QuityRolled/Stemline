using System.Buffers.Binary;
using System.Text;

namespace Stemline.Core;

/// <summary>
/// Ensemble (birleştirme) düğümü için WAV karıştırıcı. 16/24/32-bit PCM ve 32-bit float WAV okur,
/// ağırlıklı ortalama alır ve 16-bit PCM WAV yazar. FLAC gibi sıkıştırılmış biçimler desteklenmez.
/// </summary>
public static class WavMixer
{
    private sealed record WavData(int SampleRate, int Channels, int BitsPerSample, bool IsFloat, short[] Samples);

    /// <summary>Girdileri verilen ağırlıklarla birleştirir (avg_wave) ve hedefe 16-bit WAV yazar.</summary>
    public static void Mix(IReadOnlyList<string> inputPaths, IReadOnlyList<double> weights, string destinationPath)
    {
        if (inputPaths.Count == 0 || inputPaths.Count != weights.Count)
            throw new PresetFormatException(L.T("EnsembleWeightsMismatch"));
        var sum = weights.Sum();
        if (sum == 0) throw new PresetFormatException(L.T("EnsembleWeightsMismatch"));

        var clips = new List<WavData>();
        foreach (var path in inputPaths)
            clips.Add(ReadWav(path));

        var first = clips[0];
        for (var i = 1; i < clips.Count; i++)
        {
            var c = clips[i];
            if (c.SampleRate != first.SampleRate || c.Channels != first.Channels || c.BitsPerSample != first.BitsPerSample || c.IsFloat != first.IsFloat)
                throw new PresetFormatException(L.F("EnsembleFormatMismatch", Path.GetFileName(inputPaths[i]), Path.GetFileName(inputPaths[0])));
            if (c.Samples.Length != first.Samples.Length)
                throw new PresetFormatException(L.F("EnsembleLengthMismatch", Path.GetFileName(inputPaths[i]), Path.GetFileName(inputPaths[0])));
        }

        var count = first.Samples.Length;
        var mixed = new short[count];
        for (var i = 0; i < count; i++)
        {
            double acc = 0;
            for (var k = 0; k < clips.Count; k++)
                acc += clips[k].Samples[i] * weights[k];
            acc /= sum;
            mixed[i] = (short)Math.Clamp(Math.Round(acc), short.MinValue, short.MaxValue);
        }

        WritePcm16(destinationPath, first.SampleRate, first.Channels, mixed);
    }

    private static WavData ReadWav(string path)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PresetFormatException(L.F("EnsembleReadFailed", Path.GetFileName(path), ex.Message));
        }

        if (bytes.Length < 44 || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
            throw new PresetFormatException(L.F("EnsembleUnsupportedFormat", Path.GetFileName(path)));

        int sampleRate = 0, channels = 0, bits = 0, formatTag = 0, dataOffset = -1, dataLength = 0;
        var pos = 12;
        while (pos + 8 <= bytes.Length)
        {
            var chunkId = Encoding.ASCII.GetString(bytes, pos, 4);
            var chunkSize = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(pos + 4, 4));
            var body = pos + 8;
            if (chunkSize < 0) break;
            if (chunkId == "fmt " && chunkSize >= 16 && body + 16 <= bytes.Length)
            {
                formatTag = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(body, 2));
                channels = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(body + 2, 2));
                sampleRate = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(body + 4, 4));
                bits = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(body + 14, 2));
                if (formatTag == 0xFFFE && chunkSize >= 26 && body + 26 <= bytes.Length)
                    formatTag = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(body + 24, 2)); // WAVE_FORMAT_EXTENSIBLE
            }
            else if (chunkId == "data")
            {
                dataOffset = body;
                dataLength = Math.Min(chunkSize, bytes.Length - body);
            }
            pos = body + chunkSize + (chunkSize & 1);
        }

        if (formatTag == 0 || dataOffset < 0 || channels <= 0 || sampleRate <= 0)
            throw new PresetFormatException(L.F("EnsembleUnsupportedFormat", Path.GetFileName(path)));
        if (formatTag == 1 && bits is 16 or 24 or 32) { }
        else if (formatTag == 3 && bits == 32) { }
        else throw new PresetFormatException(L.F("EnsembleUnsupportedFormat", Path.GetFileName(path)));

        var bytesPerSample = bits / 8;
        var frameSize = bytesPerSample * channels;
        var frames = dataLength / frameSize;
        var samples = new short[frames * channels];
        var data = bytes.AsSpan(dataOffset, dataLength);
        for (var i = 0; i < samples.Length; i++)
        {
            var off = i * bytesPerSample;
            samples[i] = (formatTag, bits) switch
            {
                (1, 16) => BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off, 2)),
                (1, 24) => (short)(((data[off] | (data[off + 1] << 8) | (data[off + 2] << 16)) << 8) >> 16),
                (1, 32) => (short)(BinaryPrimitives.ReadInt32LittleEndian(data.Slice(off, 4)) >> 16),
                (3, 32) => (short)Math.Clamp(Math.Round(BinaryPrimitives.ReadSingleLittleEndian(data.Slice(off, 4)) * short.MaxValue), short.MinValue, short.MaxValue),
                _ => 0,
            };
        }
        return new WavData(sampleRate, channels, bits, formatTag == 3, samples);
    }

    private static void WritePcm16(string path, int sampleRate, int channels, short[] samples)
    {
        var dataBytes = samples.Length * 2;
        var bytes = new byte[44 + dataBytes];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4, 4), bytes.Length - 8);
        Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(bytes, 8);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(16, 4), 16);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(20, 2), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(22, 2), (short)channels);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24, 4), sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28, 4), sampleRate * channels * 2);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(32, 2), (short)(channels * 2));
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(34, 2), 16);
        Encoding.ASCII.GetBytes("data").CopyTo(bytes, 36);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(40, 4), dataBytes);
        for (var i = 0; i < samples.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(44 + i * 2, 2), samples[i]);

        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".part";
        try
        {
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            throw new PresetFormatException(L.F("EnsembleWriteFailed", ex.Message));
        }
    }
}
