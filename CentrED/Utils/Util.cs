namespace CentrED.Utils;

public static class Util
{
    public static T? GetRandom<T>(this ICollection<T> collection) where T : struct
    {
        if (collection.Count == 0)
            return null;
        return collection.ElementAt(Random.Shared.Next(collection.Count));
    }

    // Order in which lists of names are shown in the UI
    public static IOrderedEnumerable<T> OrderByName<T>(this IEnumerable<T> items, Func<T, string> name)
    {
        return items.OrderBy(name, StringComparer.CurrentCultureIgnoreCase);
    }

    public static IOrderedEnumerable<string> OrderByName(this IEnumerable<string> names)
    {
        return names.OrderByName(name => name);
    }
}