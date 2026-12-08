using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Pools traffic cars. Road cars are kept around the player (respawned out of sight when far away);
    /// city cars drive the street grid. Density follows the Traffic setting (Off / Low / Medium / High).
    /// </summary>
    public class TrafficManager : MonoBehaviour
    {
        static readonly int[] RoadCounts = { 0, 10, 18, 28 };
        static readonly int[] CityCounts = { 0, 0, 0, 0 };
        const int MaxRoad = 28, MaxCity = 0;

        public static TrafficManager Instance { get; private set; }

        WorldGenerator world;
        Transform player;
        readonly List<TrafficCar> roadCars = new List<TrafficCar>();
        readonly List<TrafficCar> cityCars = new List<TrafficCar>();
        System.Random rng = new System.Random(99);
        float checkTimer;
        float totalRoadLength;

        public void Init(WorldGenerator w, Transform playerTransform)
        {
            Instance = this;
            world = w;
            player = playerTransform;
            foreach (RoadPath r in world.Roads) totalRoadLength += r.Length;

            for (int i = 0; i < MaxRoad; i++) roadCars.Add(CreateCar(i));
            for (int i = 0; i < MaxCity; i++) cityCars.Add(CreateCar(i + 3));

            ApplyDensity(true);
            GameSettings.Changed += OnSettingsChanged;
        }

        void OnDestroy()
        {
            GameSettings.Changed -= OnSettingsChanged;
            if (Instance == this) Instance = null;
        }

        void OnSettingsChanged()
        {
            ApplyDensity(false);
        }

        TrafficCar CreateCar(int index)
        {
            int style;
            Vector3 half;
            // Realistic car / bus / truck models when imported, the simple procedural cars otherwise
            GameObject go = RealisticTraffic.Build(rng, out half, out style);
            if (go == null)
            {
                style = rng.NextDouble() < 0.12 ? 2 : (rng.NextDouble() < 0.3 ? 1 : 0);
                go = CarBuilder.BuildTrafficCar(style, rng.Next(100), out half);
            }
            go.name = "Traffic_" + index;
            go.transform.SetParent(transform, false);
            Layers.SetLayerRecursive(go, Layers.Traffic);
            var car = go.AddComponent<TrafficCar>();
            car.Setup(half);
            go.AddComponent<CarDamage>().SetMaxHealth(style == 0 ? 100f : 170f);
            go.SetActive(false);
            return car;
        }

        /// <summary>A traffic car blew up: its wreck stays where it is, and a fresh car takes its slot in the pool.</summary>
        public void OnCarDestroyed(TrafficCar wreck)
        {
            WantedSystem.Report(3f);
            int idx = roadCars.IndexOf(wreck);
            List<TrafficCar> list = roadCars;
            if (idx < 0) { idx = cityCars.IndexOf(wreck); list = cityCars; }
            if (idx < 0) return;
            TrafficCar fresh = CreateCar(idx + (list == cityCars ? 3 : 0));
            list[idx] = fresh;
            bool wanted = idx < (list == roadCars ? RoadCounts : CityCounts)[Mathf.Clamp(GameSettings.Traffic, 0, 3)];
            if (!wanted) return;
            fresh.gameObject.SetActive(true);
            if (list == roadCars) SpawnRoadCar(fresh, 160f, 450f);
            else SpawnCityCar(fresh);
        }

        /// <summary>The player took this car: it reappears somewhere out of sight and drives on.</summary>
        public void Recycle(TrafficCar car)
        {
            if (car == null) return;
            if (roadCars.Contains(car)) SpawnRoadCar(car, 160f, 450f);
            else if (cityCars.Contains(car)) SpawnCityCar(car);
            else Destroy(car.gameObject);
        }

        void ApplyDensity(bool initial)
        {
            int level = Mathf.Clamp(GameSettings.Traffic, 0, 3);
            int roadWanted = RoadCounts[level];
            int cityWanted = CityCounts[level];
            for (int i = 0; i < roadCars.Count; i++)
            {
                bool on = i < roadWanted;
                if (on && !roadCars[i].gameObject.activeSelf)
                {
                    roadCars[i].gameObject.SetActive(true);
                    SpawnRoadCar(roadCars[i], initial ? 40f : 150f, 450f);
                }
                else if (!on && roadCars[i].gameObject.activeSelf) roadCars[i].gameObject.SetActive(false);
            }
            for (int i = 0; i < cityCars.Count; i++)
            {
                bool on = i < cityWanted;
                if (on && !cityCars[i].gameObject.activeSelf)
                {
                    cityCars[i].gameObject.SetActive(true);
                    SpawnCityCar(cityCars[i]);
                }
                else if (!on && cityCars[i].gameObject.activeSelf) cityCars[i].gameObject.SetActive(false);
            }
        }

        RoadPath PickRoad()
        {
            float r = (float)rng.NextDouble() * totalRoadLength;
            foreach (RoadPath road in world.Roads)
            {
                if (r < road.Length) return road;
                r -= road.Length;
            }
            return world.Roads[0];
        }

        void SpawnRoadCar(TrafficCar car, float minDist, float maxDist)
        {
            Vector3 pp = player != null ? player.position : Vector3.zero;
            RoadPath best = null;
            float bestD = 0f;
            // The world is large: first look for a road point in a ring around the player
            if (player != null && world.RoadIndex != null)
            {
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float rad = Mathf.Lerp(minDist, maxDist, (float)rng.NextDouble());
                    Vector3 probe = pp + new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                    RoadPath road;
                    int idx;
                    float dist;
                    if (!world.RoadIndex.FindNearest(probe, 90f, out road, out idx, out dist)) continue;
                    float pd = Vector3.Distance(road.Points[idx], pp);
                    if (pd < minDist || pd > maxDist) continue;
                    best = road;
                    bestD = road.Distances[idx];
                    break;
                }
            }
            for (int attempt = 0; attempt < 25 && best == null; attempt++)
            {
                RoadPath road = PickRoad();
                float d = (float)rng.NextDouble() * road.Length;
                Vector3 p, f;
                road.Sample(d, out p, out f);
                float pd = Vector3.Distance(p, pp);
                if (pd > minDist && pd < maxDist || attempt == 24)
                {
                    best = road;
                    bestD = d;
                }
            }
            if (best == null) return;
            int dir = rng.NextDouble() < 0.5 ? 1 : -1;
            bool outer = best.LanesPerDirection < 2 || rng.NextDouble() < 0.6;
            float lane = outer ? best.OuterLaneOffset : best.InnerLaneOffset;
            float cruise = best.LanesPerDirection >= 2 ? (outer ? 20f : 25f) : 14f;
            cruise *= 0.85f + (float)rng.NextDouble() * 0.3f;
            CarDamage cd = car.GetComponent<CarDamage>();
            if (cd != null && !cd.Destroyed) cd.Restore();
            car.InitRoad(best, bestD, dir, lane, cruise);
        }

        void SpawnCityCar(TrafficCar car)
        {
            int n = WorldGenerator.CityGridCount;
            int x = rng.Next(n + 1), z = rng.Next(n + 1);
            int nx = x, nz = z;
            if (rng.NextDouble() < 0.5) nx = x < n ? x + 1 : x - 1;
            else nz = z < n ? z + 1 : z - 1;
            car.InitCity(x, z, nx, nz, world.CityHeight, 9f + (float)rng.NextDouble() * 4f, rng);
        }

        void Update()
        {
            if (player == null) return;
            checkTimer -= Time.deltaTime;
            if (checkTimer > 0f) return;
            checkTimer = 0.5f;
            Vector3 pp = player.position;
            foreach (TrafficCar car in roadCars)
            {
                if (!car.gameObject.activeSelf) continue;
                float d = Vector3.Distance(car.transform.position, pp);
                if (car.NeedsRespawn || d > 550f) SpawnRoadCar(car, 160f, 450f);
            }
        }
    }
}
