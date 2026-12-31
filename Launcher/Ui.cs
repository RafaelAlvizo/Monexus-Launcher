using System.ComponentModel;
using System.Diagnostics;
using System.Windows;

namespace SidneyHarbour;

internal static class Ui
{
    internal static bool Spanish { get; private set; }
    internal static string T(string english, string spanish) => Spanish ? spanish : english;

    internal static void UseSpanish(bool spanish)
    {
        Spanish = spanish;
        void Label(string key, string en, string es) => Application.Current.Resources[key] = T(en, es);
        Label("BooksLabel", "Books", "Libros");
        Label("MinimizeLabel", "Minimize", "Minimizar");
        Label("MaximizeLabel", "Maximize", "Maximizar");
        Label("RestoreLabel", "Restore", "Restaurar");
        Label("CloseLabel", "Close", "Cerrar");
        Label("ArtworkLabel", "Change game artwork", "Cambiar portada");
        Label("SettingsLabel", "Settings", "Ajustes");
        Label("OptionsLabel", "Game Options", "Opciones");
        Label("CheckLabel", "Check for Updates", "Buscar actualizaciones");
        Label("NewsLabel", "See What’s New", "Ver novedades");
        Label("BrowseLabel", "Browse games", "Explorar juegos");
        Label("FilterLabel", "Installed only", "Solo instalados");
        Label("ViewLabel", "View game   →", "Ver juego   →");
        Label("EmptyLabel", "No games installed yet. Clear Installed only to see the games you can download.",
            "Aún no has instalado juegos. Desmarca Solo instalados para ver los juegos disponibles.");
        Label("GeneralLabel", "General", "General");
        Label("LanguageLabel", "Language", "Idioma");
        Label("StartupLabel", "Open when Windows starts", "Abrir al iniciar Windows");
        Label("PlayLabel", "When I play", "Al jugar");
        Label("HideLabel", "Hide Launcher", "Ocultar launcher");
        Label("KeepLabel", "Keep Open", "Mantener abierto");
        Label("UpdatesLabel", "Updates", "Actualizaciones");
        Label("AutoLabel", "Update Automatically", "Actualizar automáticamente");
        Label("AutoHint", "Update installed games on startup and check for launcher updates. Play always checks the required version.",
            "Al iniciar, actualiza el juego instalado y busca nuevas versiones del launcher. Jugar siempre comprueba la versión obligatoria.");
        Label("FolderLabel", "Install Folder", "Carpeta de instalación");
        Label("ChangeLabel", "Change", "Cambiar");
        Label("AboutLabel", "About", "Acerca de");
        Label("CreditsLabel", "Created by Monexus", "Creado por Monexus");
        Label("HelpLabel", "Help", "Ayuda");
        Label("PrivacyLabel", "Privacy", "Privacidad");
        Label("TermsLabel", "Terms", "Términos");

        Label("SeriesLabel", "Threadneedle Street Mysteries by Thea Dueck", "Misterios de Threadneedle Street de Thea Dueck");
        Label("BooksTitle", "The Books Behind Sidney Harbour", "Los libros que inspiraron Sidney Harbour");
        Label("BooksIntro", "Grace designs needlework and solves mysteries in Sidney-by-the-Sea,\nthe coastal town that inspired our game.",
            "Grace diseña bordados y resuelve misterios en Sidney-by-the-Sea,\nel pueblo costero que inspiró nuestro juego.");
        Label("StartLabel", "Start Here", "Empieza aquí");
        Label("AllLabel", "All Books", "Todos los libros");
        Label("FirstLabel", "New to the series? Start here", "¿Primera vez en la serie? Empieza aquí");
        Label("FirstCopy", "A local man is found dead. Grace starts to notice what others miss.",
            "Un vecino aparece muerto. Grace descubre pistas que otros pasan por alto.");
        Label("DirectLabel", "Buy From Thea", "Comprar a Thea");
        Label("AmazonLabel", "Buy on Amazon", "En Amazon");
        Label("SetLabel", "Box set", "Colección");
        Label("SetTitle", "Books 1–3\nTogether", "Libros 1–3\njuntos");
        Label("SetCopy", "The first 3 mysteries", "Los 3 primeros misterios");
        Label("GetSet", "Get the Set", "Ver colección");
        Label("OrderLabel", "All Books, in Reading Order", "Todos los libros en orden de lectura");
        Label("NewLabel", "New", "Nuevo");
        Label("CoverLabel", "Book cover", "Portada");
        Label("PatternLabel", "Pattern", "Patrón");
        Label("PhotoLabel", "Photo", "Foto");
        Label("StitchTitle", "Stitch Along", "Borda con Thea");
        Label("StitchCopy", "Get free cross-stitch patterns by Thea. You’ll need a theadueck.com account.",
            "Descarga patrones gratuitos de punto de cruz con tu cuenta de theadueck.com.");
        Label("PatternsLink", "Get Free Patterns", "Ver patrones gratis");
        Label("AuthorTitle", "Meet Thea Dueck", "Conoce a Thea Dueck");
        Label("AuthorCopy", "She lives in Sidney, British Columbia, and has designed needlework since 1989.",
            "Vive en Sidney, Columbia Británica, y diseña bordados desde 1989.");
        Label("AuthorLink", "Visit Thea’s Website", "Visita la web de Thea");
        Label("GameFeature", "In Game",
            "En el juego");
        Label("Discover", "Discover the world of\nSidney Harbour!",
            "¡Descubre el mundo de\nSidney Harbour!");
        Label("Inspired", "Inspired by the books of Thea Dueck",
            "Inspirado en los libros de Thea Dueck");
        Label("PatchHeading", "Patch 0.4.5 Notes\nSidney Harbour",
            "Notas de la versión 0.4.5\nSidney Harbour");
        Label("Byline", "Game Updates  |  Monexus  |  12/28/2026",
            "Actualizaciones  |  Monexus  |  28/12/2026");
        Label("SummaryText", "Summer’s tour now points out daily quests and Thea Dueck’s designs at the Stitchery. We’ve also changed how you furnish your home. Play Together is temporarily unavailable, but you can still explore Sidney Harbour in Single Player.",
            "Summer ahora te muestra las misiones diarias y los diseños de Thea Dueck en The Stitchery. También cambiamos la forma de amueblar tu casa. El modo multijugador está temporalmente desactivado. Puedes seguir explorando Sidney Harbour en solitario.");
        Label("NewsTitle", "What’s New?",
            "Novedades");
        Label("ResetIntro", "On your first visit after this update, ",
            "La primera vez que entres después de actualizar, ");
        Label("ResetWarning", "your furniture resets.",
            "se restablecerán tus muebles.");
        Label("ResetCopy", " Each house starts with a bed, a wardrobe, a TV and a chore board. This replaces placed and stored furniture, including pieces you bought. You keep your house, paint, garden and coins.",
            " Cada casa tendrá una cama, un armario, una televisión y un tablero de tareas. Estos reemplazan los muebles colocados y guardados, incluidos los que compraste. Conservarás tu casa, pintura, jardín y monedas.");
        Label("QuestNote", "Follow Summer to find the Map, Quest and Phone buttons.",
            "Sigue a Summer para encontrar los botones del mapa, las misiones y el teléfono.");
        Label("WorkshopNote", "Visit the Stitchery to explore Thea Dueck’s patterns and courses from The Victoria Sampler.",
            "Visita The Stitchery para ver los patrones de Thea Dueck y los cursos de The Victoria Sampler.");
        Label("TaskNote", "Check the Quests window for new Home Tasks and Town Tasks each day.",
            "En Misiones encontrarás nuevas tareas diarias para tu casa y el pueblo.");
        Label("FixedTitle", "Fixed",
            "Correcciones");
        Label("ChangeCopy", "When you switch house models, the essentials now move to the right rooms. The bed and wardrobe go in the bedroom. You’ll find the TV in the living room and the chore board on the wall.",
            "Al cambiar de modelo de casa, los muebles básicos ahora van a la habitación correcta. Encontrarás la cama y el armario en el dormitorio, la televisión en la sala y el tablero de tareas en la pared.");
        Label("DecorNote", "Decorate now shows only furniture in your bag. Placing a piece takes it out of the bag.",
            "Decorar ahora solo muestra los muebles que llevas en la bolsa. Al colocar un mueble, sale de la bolsa.");
        Label("TutorialNote", "The tutorial now highlights the Bank pin and shows how to move around Town View.",
            "El tutorial ahora destaca el banco en el mapa y muestra cómo recorrer el pueblo.");
        Label("TourNote", "At the Stitchery, Summer’s tour keeps unrelated markers out of the way while you explore the two workshop links.",
            "En The Stitchery, Summer oculta los demás indicadores mientras exploras los dos enlaces del taller.");
        Label("LoginTitle", "Sign in to Sidney Harbour", "Entra a Sidney Harbour");
        Label("LoginCopy", "The launcher and game will remember you on this Windows account. You can sign out in either one.",
            "El launcher y el juego recordarán tu sesión en esta cuenta de Windows. Puedes cerrarla desde cualquiera de los dos.");
        Label("EmailLabel", "_Email", "_Correo electrónico");
        Label("PasswordLabel", "_Password", "C_ontraseña");
        Label("SignInLabel", "Sign in", "Iniciar sesión");
        Label("CancelLabel", "Cancel", "Cancelar");
        Label("RegisterHint", "Open the game to create an account or reset your password.",
            "Abre el juego para crear una cuenta o restablecer tu contraseña.");
        Label("RefreshLabel", "Check again", "Volver a buscar");
        Label("DoneLabel", "Done", "Listo");
        Label("UpdateTitle", "New version available", "Nueva versión disponible");
        Label("RestartLabel", "The launcher will restart after the update.", "El launcher se reiniciará después de actualizarse.");
        Label("LaterLabel", "Later", "Más tarde");
        Label("UpdateNowLabel", "Update now", "Actualizar");
    }

    internal static void OpenLink(Window owner, string url)
    {
        try
        {
            var target = new Uri(url, UriKind.Absolute);
            if (target.Scheme != Uri.UriSchemeHttps) throw new UriFormatException();
            Process.Start(new ProcessStartInfo(target.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or UriFormatException)
        {
            MessageBox.Show(owner, T("Couldn’t open your browser.", "No se pudo abrir el navegador.") + "\n\n" + url,
                "Monexus Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
