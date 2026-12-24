using System.Globalization;

namespace IRacingBackup
{
    /// <summary>Oberflächensprache. Jeder Text steht mit beiden Fassungen direkt an seiner Verwendung.</summary>
    public static class L
    {
        public static bool English;

        public static string T(string german, string english) { return English ? english : german; }

        public static string T(string german, string english, params object[] values)
        {
            return string.Format(CultureInfo.InvariantCulture, T(german, english), values);
        }

        /// <param name="saved">«de», «en» oder leer. Leer heisst: Sprache von Windows, alles ausser Deutsch wird Englisch.</param>
        public static void Use(string saved)
        {
            English = saved == "en" || (saved != "de" && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "de");
        }
    }

    /// <summary>Zweisprachiger Text, der erst beim Anzeigen übersetzt wird.</summary>
    public sealed class Text
    {
        public readonly string German;
        public readonly string English;

        public Text(string german, string english) { German = german; English = english; }
        public override string ToString() { return L.T(German, English); }
    }
}
