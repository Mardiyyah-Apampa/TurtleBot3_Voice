using System;
using System.IO;
using UnityEngine;

public static class WavUtility
{
    public static byte[] FromAudioClip(AudioClip clip)
    {
        using (MemoryStream stream = new MemoryStream())
        {
            const int headerSize = 44;

            float[] samples = new float[clip.samples * clip.channels];
            clip.GetData(samples, 0);

            short[] intData = new short[samples.Length];
            byte[] bytesData = new byte[samples.Length * 2];

            const float rescaleFactor = 32767;

            for (int i = 0; i < samples.Length; i++)
            {
                intData[i] = (short)(samples[i] * rescaleFactor);
                byte[] byteArr = BitConverter.GetBytes(intData[i]);
                byteArr.CopyTo(bytesData, i * 2);
            }

            int fileSize = headerSize + bytesData.Length;

            WriteString(stream, "RIFF");
            WriteInt(stream, fileSize - 8);
            WriteString(stream, "WAVE");
            WriteString(stream, "fmt ");
            WriteInt(stream, 16);
            WriteShort(stream, 1);
            WriteShort(stream, (short)clip.channels);
            WriteInt(stream, clip.frequency);
            WriteInt(stream, clip.frequency * clip.channels * 2);
            WriteShort(stream, (short)(clip.channels * 2));
            WriteShort(stream, 16);
            WriteString(stream, "data");
            WriteInt(stream, bytesData.Length);

            stream.Write(bytesData, 0, bytesData.Length);

            return stream.ToArray();
        }
    }

    private static void WriteString(Stream stream, string value)
    {
        foreach (char c in value)
        {
            stream.WriteByte((byte)c);
        }
    }

    private static void WriteInt(Stream stream, int value)
    {
        byte[] bytes = BitConverter.GetBytes(value);
        stream.Write(bytes, 0, bytes.Length);
    }

    private static void WriteShort(Stream stream, short value)
    {
        byte[] bytes = BitConverter.GetBytes(value);
        stream.Write(bytes, 0, bytes.Length);
    }
}