using System.Collections.Generic;
using ForecastPlanner.Models;

namespace ForecastPlanner.Services;

/// <summary>
/// The embedded gazetteer behind location search. Offsets are standard time; daylight saving is not modelled.
/// </summary>
public static class CityCatalog
{
    public static IReadOnlyList<City> All { get; } =
    [
        new("Lisbon", "", "Portugal", 38.72, -9.14, 0, Climate.Mediterranean),
        new("London", "England", "United Kingdom", 51.51, -0.13, 0, Climate.Oceanic),
        new("Tallinn", "", "Estonia", 59.44, 24.75, 2, Climate.Continental),
        new("New York", "New York", "United States", 40.71, -74.01, -5, Climate.Temperate),
        new("Tokyo", "", "Japan", 35.68, 139.69, 9, Climate.Temperate),
        new("Sydney", "New South Wales", "Australia", -33.87, 151.21, 10, Climate.Subtropical),
        new("Paris", "", "France", 48.86, 2.35, 1, Climate.Oceanic),
        new("Berlin", "", "Germany", 52.52, 13.40, 1, Climate.Temperate),
        new("Madrid", "", "Spain", 40.42, -3.70, 1, Climate.Mediterranean),
        new("Barcelona", "Catalonia", "Spain", 41.39, 2.17, 1, Climate.Mediterranean),
        new("Rome", "", "Italy", 41.90, 12.50, 1, Climate.Mediterranean),
        new("Milan", "Lombardy", "Italy", 45.46, 9.19, 1, Climate.Temperate),
        new("Amsterdam", "", "Netherlands", 52.37, 4.90, 1, Climate.Oceanic),
        new("Brussels", "", "Belgium", 50.85, 4.35, 1, Climate.Oceanic),
        new("Vienna", "", "Austria", 48.21, 16.37, 1, Climate.Temperate),
        new("Zurich", "", "Switzerland", 47.38, 8.54, 1, Climate.Temperate),
        new("Geneva", "", "Switzerland", 46.20, 6.14, 1, Climate.Temperate),
        new("Munich", "Bavaria", "Germany", 48.14, 11.58, 1, Climate.Temperate),
        new("Hamburg", "", "Germany", 53.55, 9.99, 1, Climate.Oceanic),
        new("Prague", "", "Czechia", 50.08, 14.44, 1, Climate.Temperate),
        new("Warsaw", "", "Poland", 52.23, 21.01, 1, Climate.Continental),
        new("Budapest", "", "Hungary", 47.50, 19.04, 1, Climate.Temperate),
        new("Copenhagen", "", "Denmark", 55.68, 12.57, 1, Climate.Oceanic),
        new("Stockholm", "", "Sweden", 59.33, 18.07, 1, Climate.Continental),
        new("Oslo", "", "Norway", 59.91, 10.75, 1, Climate.Continental),
        new("Helsinki", "", "Finland", 60.17, 24.94, 2, Climate.Continental),
        new("Riga", "", "Latvia", 56.95, 24.11, 2, Climate.Continental),
        new("Vilnius", "", "Lithuania", 54.69, 25.28, 2, Climate.Continental),
        new("Tartu", "", "Estonia", 58.38, 26.72, 2, Climate.Continental),
        new("Reykjavik", "", "Iceland", 64.15, -21.94, 0, Climate.Subarctic),
        new("Dublin", "", "Ireland", 53.35, -6.26, 0, Climate.Oceanic),
        new("Edinburgh", "Scotland", "United Kingdom", 55.95, -3.19, 0, Climate.Oceanic),
        new("Manchester", "England", "United Kingdom", 53.48, -2.24, 0, Climate.Oceanic),
        new("Porto", "", "Portugal", 41.15, -8.61, 0, Climate.Mediterranean),
        new("Athens", "", "Greece", 37.98, 23.73, 2, Climate.Mediterranean),
        new("Istanbul", "", "Türkiye", 41.01, 28.98, 3, Climate.Mediterranean),
        new("Kyiv", "", "Ukraine", 50.45, 30.52, 2, Climate.Continental),
        new("Bucharest", "", "Romania", 44.43, 26.10, 2, Climate.Continental),
        new("Tromsø", "", "Norway", 69.65, 18.96, 1, Climate.Subarctic),
        new("Cairo", "", "Egypt", 30.04, 31.24, 2, Climate.Arid),
        new("Marrakesh", "", "Morocco", 31.63, -7.99, 1, Climate.Arid),
        new("Lagos", "", "Nigeria", 6.52, 3.38, 1, Climate.Tropical),
        new("Nairobi", "", "Kenya", -1.29, 36.82, 3, Climate.Subtropical),
        new("Cape Town", "Western Cape", "South Africa", -33.92, 18.42, 2, Climate.Mediterranean),
        new("Johannesburg", "Gauteng", "South Africa", -26.20, 28.05, 2, Climate.Subtropical),
        new("Dubai", "", "United Arab Emirates", 25.20, 55.27, 4, Climate.Arid),
        new("Riyadh", "", "Saudi Arabia", 24.71, 46.68, 3, Climate.Arid),
        new("Tel Aviv", "", "Israel", 32.09, 34.78, 2, Climate.Mediterranean),
        new("Mumbai", "Maharashtra", "India", 19.08, 72.88, 5.5, Climate.Tropical),
        new("Delhi", "", "India", 28.61, 77.21, 5.5, Climate.Subtropical),
        new("Bengaluru", "Karnataka", "India", 12.97, 77.59, 5.5, Climate.Tropical),
        new("Bangkok", "", "Thailand", 13.76, 100.50, 7, Climate.Tropical),
        new("Singapore", "", "Singapore", 1.35, 103.82, 8, Climate.Tropical),
        new("Kuala Lumpur", "", "Malaysia", 3.14, 101.69, 8, Climate.Tropical),
        new("Jakarta", "", "Indonesia", -6.21, 106.85, 7, Climate.Tropical),
        new("Hanoi", "", "Vietnam", 21.03, 105.85, 7, Climate.Subtropical),
        new("Hong Kong", "", "China", 22.32, 114.17, 8, Climate.Subtropical),
        new("Shanghai", "", "China", 31.23, 121.47, 8, Climate.Temperate),
        new("Beijing", "", "China", 39.90, 116.41, 8, Climate.Continental),
        new("Seoul", "", "South Korea", 37.57, 126.98, 9, Climate.Continental),
        new("Osaka", "", "Japan", 34.69, 135.50, 9, Climate.Temperate),
        new("Sapporo", "Hokkaido", "Japan", 43.06, 141.35, 9, Climate.Continental),
        new("Taipei", "", "Taiwan", 25.03, 121.57, 8, Climate.Subtropical),
        new("Manila", "", "Philippines", 14.60, 120.98, 8, Climate.Tropical),
        new("Melbourne", "Victoria", "Australia", -37.81, 144.96, 10, Climate.Oceanic),
        new("Brisbane", "Queensland", "Australia", -27.47, 153.03, 10, Climate.Subtropical),
        new("Perth", "Western Australia", "Australia", -31.95, 115.86, 8, Climate.Mediterranean),
        new("Auckland", "", "New Zealand", -36.85, 174.76, 12, Climate.Oceanic),
        new("Wellington", "", "New Zealand", -41.29, 174.78, 12, Climate.Oceanic),
        new("Honolulu", "Hawaii", "United States", 21.31, -157.86, -10, Climate.Tropical),
        new("Anchorage", "Alaska", "United States", 61.22, -149.90, -9, Climate.Subarctic),
        new("Vancouver", "British Columbia", "Canada", 49.28, -123.12, -8, Climate.Oceanic),
        new("Seattle", "Washington", "United States", 47.61, -122.33, -8, Climate.Oceanic),
        new("Portland", "Oregon", "United States", 45.52, -122.68, -8, Climate.Oceanic),
        new("San Francisco", "California", "United States", 37.77, -122.42, -8, Climate.Mediterranean),
        new("Los Angeles", "California", "United States", 34.05, -118.24, -8, Climate.Mediterranean),
        new("San Diego", "California", "United States", 32.72, -117.16, -8, Climate.Mediterranean),
        new("Las Vegas", "Nevada", "United States", 36.17, -115.14, -8, Climate.Arid),
        new("Phoenix", "Arizona", "United States", 33.45, -112.07, -7, Climate.Arid),
        new("Denver", "Colorado", "United States", 39.74, -104.99, -7, Climate.Continental),
        new("Austin", "Texas", "United States", 30.27, -97.74, -6, Climate.Subtropical),
        new("Dallas", "Texas", "United States", 32.78, -96.80, -6, Climate.Subtropical),
        new("Houston", "Texas", "United States", 29.76, -95.37, -6, Climate.Subtropical),
        new("Chicago", "Illinois", "United States", 41.88, -87.63, -6, Climate.Continental),
        new("Minneapolis", "Minnesota", "United States", 44.98, -93.27, -6, Climate.Continental),
        new("Atlanta", "Georgia", "United States", 33.75, -84.39, -5, Climate.Temperate),
        new("Miami", "Florida", "United States", 25.76, -80.19, -5, Climate.Tropical),
        new("Washington", "District of Columbia", "United States", 38.91, -77.04, -5, Climate.Temperate),
        new("Boston", "Massachusetts", "United States", 42.36, -71.06, -5, Climate.Temperate),
        new("Toronto", "Ontario", "Canada", 43.65, -79.38, -5, Climate.Continental),
        new("Montreal", "Quebec", "Canada", 45.50, -73.57, -5, Climate.Continental),
        new("Calgary", "Alberta", "Canada", 51.05, -114.07, -7, Climate.Continental),
        new("Mexico City", "", "Mexico", 19.43, -99.13, -6, Climate.Subtropical),
        new("Havana", "", "Cuba", 23.11, -82.37, -5, Climate.Tropical),
        new("Bogotá", "", "Colombia", 4.71, -74.07, -5, Climate.Oceanic),
        new("Lima", "", "Peru", -12.05, -77.04, -5, Climate.Arid),
        new("Santiago", "", "Chile", -33.45, -70.67, -4, Climate.Mediterranean),
        new("Buenos Aires", "", "Argentina", -34.60, -58.38, -3, Climate.Subtropical),
        new("São Paulo", "", "Brazil", -23.55, -46.63, -3, Climate.Subtropical),
        new("Rio de Janeiro", "", "Brazil", -22.91, -43.17, -3, Climate.Tropical),
        new("Montevideo", "", "Uruguay", -34.90, -56.16, -3, Climate.Subtropical),
        new("Ushuaia", "Tierra del Fuego", "Argentina", -54.80, -68.30, -3, Climate.Subarctic)
    ];

    public static City Default => All[0];

    public static City Find(string name)
    {
        foreach (var city in All)
        {
            if (city.Name == name)
                return city;
        }

        return Default;
    }
}
