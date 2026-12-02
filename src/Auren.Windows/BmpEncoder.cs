namespace Auren.Windows;

/// <summary>
/// Encodage BMP 32bpp non compressé à la main (en-têtes BITMAPFILEHEADER
/// + BITMAPINFOHEADER, 54 octets, puis les pixels bruts) pour la capacité
/// 083 (capture d'écran) — aucune bibliothèque d'image, donc aucune
/// dépendance NuGet. Contrairement au reste de ce projet, cette classe
/// n'a rien de spécifique à Windows (pur calcul sur un buffer de pixels
/// déjà en mémoire, aucun appel P/Invoke) — même raisonnement que
/// <see cref="ProcessControl"/> et <see cref="ScreenPrivacyGuard"/> —
/// donc testée pour de vrai dans l'environnement de développement Linux.
/// </summary>
internal static class BmpEncoder
{
    public static byte[] Encode(int width, int height, byte[] topDownBgra)
    {
        const int fileHeaderSize = 14;
        const int infoHeaderSize = 40;
        var fileSize = fileHeaderSize + infoHeaderSize + topDownBgra.Length;

        using var stream = new MemoryStream(fileSize);
        using var writer = new BinaryWriter(stream);

        // BITMAPFILEHEADER
        writer.Write((byte)'B');
        writer.Write((byte)'M');
        writer.Write(fileSize);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write(fileHeaderSize + infoHeaderSize);

        // BITMAPINFOHEADER — hauteur négative = DIB top-down, même
        // convention que la lecture GetDIBits côté capture.
        writer.Write(infoHeaderSize);
        writer.Write(width);
        writer.Write(-height);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(0); // BI_RGB
        writer.Write(topDownBgra.Length);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);

        writer.Write(topDownBgra);
        writer.Flush();
        return stream.ToArray();
    }
}
