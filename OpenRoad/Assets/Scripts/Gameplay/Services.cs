using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    public enum ServiceKind { Police, Hospital, Restaurant, Clothing, GunShop, Bank, Hotel, Store, Mall, Garage, GasStation, CarDealer, RealEstate, Nightclub, House }

    /// <summary>A place the player can use (enter, shop, respawn at): its street-side entrance and facing.</summary>
    public class ServicePoint
    {
        public string Name;
        public ServiceKind Kind;
        public Vector3 Entrance;
        public Quaternion Facing = Quaternion.identity;
        /// <summary>Only an icon on the map (the place handles its own doors, e.g. the Grand Hotel).</summary>
        public bool MapOnly;
    }

    /// <summary>Registry of service points (filled while the cities are generated).</summary>
    public static class Services
    {
        public static readonly List<ServicePoint> All = new List<ServicePoint>();

        public static void Register(string name, ServiceKind kind, Vector3 entrance, Quaternion facing)
        {
            All.Add(new ServicePoint { Name = name, Kind = kind, Entrance = entrance, Facing = facing });
        }

        static readonly Dictionary<string, int> houseNo = new Dictionary<string, int>();
        public static int HouseCount { get; private set; }

        /// <summary>A private house: its front door (outside spot, facing the street) gets a walk-in home.</summary>
        public static void RegisterHouse(Vector3 entrance, Quaternion facing)
        {
            string region = WorldLayout.RegionName(entrance.x, entrance.z) ?? "Oldharbor";
            int n;
            houseNo.TryGetValue(region, out n);
            n++;
            houseNo[region] = n;
            HouseCount++;
            All.Add(new ServicePoint { Name = "House No. " + n + ", " + region, Kind = ServiceKind.House, Entrance = entrance, Facing = Quaternion.Euler(0f, facing.eulerAngles.y, 0f) });
        }

        public static void ClearAll()
        {
            All.Clear();
            houseNo.Clear();
            HouseCount = 0;
        }

        /// <summary>What a building's sign makes it (null = nothing to use there).</summary>
        public static bool KindFor(string sign, out ServiceKind kind)
        {
            kind = ServiceKind.Store;
            switch (sign)
            {
                case "POLICE": case "SHERIFF": case "RANGER STATION": kind = ServiceKind.Police; return true;
                case "HOSPITAL": case "CLINIC": kind = ServiceKind.Hospital; return true;
                case "HOTEL": kind = ServiceKind.Hotel; return true;
                case "MALL": kind = ServiceKind.Mall; return true;
                case "BANK": kind = ServiceKind.Bank; return true;
                case "GUN SHOP": case "PAWN": kind = ServiceKind.GunShop; return true;
                case "AUTO SHOP": kind = ServiceKind.Garage; return true;
                case "CAR DEALER": kind = ServiceKind.CarDealer; return true;
                case "CLOTHES": case "SURF SHOP": case "TATTOO": kind = ServiceKind.Clothing; return true;
                case "REAL ESTATE": kind = ServiceKind.RealEstate; return true;
                case "NIGHTCLUB": kind = ServiceKind.Nightclub; return true;
                case "DINER": case "SALOON": case "PIZZA": case "CAFE": case "BAR": case "TACOS": case "ICE CREAM": case "BURGERS": kind = ServiceKind.Restaurant; return true;
                case "SUPERMARKET": case "GENERAL STORE": case "LIQUOR": kind = ServiceKind.Store; return true;
            }
            return false;
        }

        public static string KindTitle(ServiceKind k)
        {
            switch (k)
            {
                case ServiceKind.GunShop: return "Gun Shop";
                case ServiceKind.Garage: return "Auto Shop";
                case ServiceKind.GasStation: return "Gas Station";
                case ServiceKind.CarDealer: return "Car Dealer";
                case ServiceKind.RealEstate: return "Real Estate";
                case ServiceKind.Police: return "Police Station";
                case ServiceKind.Nightclub: return "Nightclub";
                case ServiceKind.House: return "House";
                default: return k.ToString();
            }
        }

        public static ServicePoint Nearest(Vector3 p, ServiceKind kind)
        {
            ServicePoint best = null;
            float bd = float.MaxValue;
            foreach (ServicePoint s in All)
            {
                if (s.Kind != kind) continue;
                float d = (s.Entrance - p).sqrMagnitude;
                if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        public static ServicePoint NearestAny(Vector3 p, float range)
        {
            ServicePoint best = null;
            float bd = float.MaxValue;
            foreach (ServicePoint s in All)
            {
                if (s.MapOnly) continue;
                Vector3 d = s.Entrance - p;
                if (Mathf.Abs(d.y) > 4f) continue;
                float sq = d.x * d.x + d.z * d.z;
                // clubs have a wide doorway (the whole red carpet / canopy counts)
                float r = s.Kind == ServiceKind.Nightclub ? Mathf.Max(range, 6f) : range;
                if (sq < r * r && sq < bd) { bd = sq; best = s; }
            }
            return best;
        }

        public static ServicePoint ByName(string name)
        {
            foreach (ServicePoint s in All) if (s.Name == name) return s;
            return null;
        }
    }
}
