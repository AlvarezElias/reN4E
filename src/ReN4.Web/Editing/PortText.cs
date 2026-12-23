using ReN4.Web.Live;

namespace ReN4.Web.Editing;

/// <summary>How the editor words the state of the PD port, which carries both power and images from the computer.</summary>
public static class PortText
{
    public static string Short(DeviceLink link) => link switch
    {
        DeviceLink.Connected => "conectado",
        DeviceLink.Connecting => "conectando…",
        DeviceLink.Disconnected => "sin conexión",
        _ => "sin señal de reN4",
    };

    public static string Long(DeviceLink link) => link switch
    {
        DeviceLink.Connected => "Conectado a la computadora: recibe energía e imágenes.",
        DeviceLink.Connecting => "Conectando con el N4E…",
        DeviceLink.Disconnected => "Sin conexión. Revisá el cable de la computadora en este puerto.",
        _ => "Sin señal de reN4: no se sabe si está conectado.",
    };

    public static string Css(DeviceLink link) => link switch
    {
        DeviceLink.Connected => "ok",
        DeviceLink.Disconnected => "off",
        _ => "wait",
    };
}
