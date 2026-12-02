namespace Auren.Windows;

/// <summary>
/// Capacité 085 (zones privées écran et redaction avant cloud). Deux
/// gardes complémentaires, appliquées par <see cref="WindowsNativeGateway"/>
/// autour de <see cref="ScreenCaptureInterop"/> :
///
/// 1. Refus total si la fenêtre CIBLE elle-même correspond au motif privé
///    (<see cref="IsPrivate"/>) — jamais de capture, même partielle, d'un
///    gestionnaire de mots de passe par exemple.
/// 2. Pour une capture plein écran, noircissement des rectangles des
///    AUTRES fenêtres visibles qui correspondent au motif privé
///    (<see cref="RedactPrivateWindows"/>) — une fenêtre sensible ouverte
///    en arrière-plan ne doit pas fuiter dans une capture demandée pour
///    autre chose.
///
/// Contrairement au reste de ce projet, cette classe ne fait aucun appel
/// Win32/COM — pur calcul sur un buffer de pixels déjà en mémoire — donc
/// testée pour de vrai dans l'environnement de développement Linux, pas seulement via un
/// chemin platform_not_supported.
///
/// Liste par défaut volontairement restreinte aux gestionnaires de mots
/// de passe les plus courants et au mot "password"/"credential" — un
/// point de départ documenté, pas une liste exhaustive ; à étendre plus
/// tard si besoin, pas une garantie de confidentialité totale.
/// </summary>
internal static class ScreenPrivacyGuard
{
    private static readonly string[] DefaultDenylistSubstrings =
    [
        "password", "credential", "keepass", "bitwarden", "1password", "lastpass", "dashlane",
    ];

    public static bool IsPrivate(string? windowTitle) =>
        !string.IsNullOrEmpty(windowTitle) &&
        DefaultDenylistSubstrings.Any(pattern => windowTitle.Contains(pattern, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Noircit dans <paramref name="pixelsBgra"/> (buffer top-down, 4
    /// octets/pixel) la portion de chaque fenêtre de <paramref name="allWindows"/>
    /// dont le titre est privé et qui recouvre la région capturée
    /// (<paramref name="captureLeft"/>/<paramref name="captureTop"/>,
    /// taille <paramref name="bufferWidth"/>x<paramref name="bufferHeight"/>).
    /// Modifie le buffer en place ; renvoie le nombre de fenêtres
    /// réellement redactées (0 si aucune ne recouvre la capture).
    /// </summary>
    public static int RedactPrivateWindows(
        byte[] pixelsBgra,
        int bufferWidth,
        int bufferHeight,
        int captureLeft,
        int captureTop,
        IReadOnlyList<(string Title, int Left, int Top, int Width, int Height)> allWindows)
    {
        var redactedCount = 0;
        foreach (var window in allWindows)
        {
            if (!IsPrivate(window.Title))
                continue;

            var rectLeft = Math.Max(window.Left - captureLeft, 0);
            var rectTop = Math.Max(window.Top - captureTop, 0);
            var rectRight = Math.Min(window.Left + window.Width - captureLeft, bufferWidth);
            var rectBottom = Math.Min(window.Top + window.Height - captureTop, bufferHeight);
            if (rectRight <= rectLeft || rectBottom <= rectTop)
                continue; // la fenêtre privée ne recouvre pas la région capturée

            for (var y = rectTop; y < rectBottom; y++)
            {
                var rowStart = y * bufferWidth * 4;
                for (var x = rectLeft; x < rectRight; x++)
                {
                    var idx = rowStart + x * 4;
                    pixelsBgra[idx] = 0;
                    pixelsBgra[idx + 1] = 0;
                    pixelsBgra[idx + 2] = 0;
                    pixelsBgra[idx + 3] = 255;
                }
            }

            redactedCount++;
        }

        return redactedCount;
    }
}
