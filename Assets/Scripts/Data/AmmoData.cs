using UnityEngine;
using System.Collections.Generic;
using Scavenger.Audio;

[System.Serializable]
public class AmmoData : IData
{
    public int id;
    public float SearchRadius;
    public float SearchAngle;
    public float ExplosionRadius;
    public float damage;
    public float groggy;
    public int bulletsPerShot;
    public float bulletDegree;
    public float fireRate;
    public float spreadPerShot;
    public float maxSpread;
    public float spreadRecoveryRate = 1f;
    public int maxAmmo;
    public int specialBuff;
    public SoundKey fireSoundKey = SoundKey.None;
    public SoundKey impactSoundKey = SoundKey.None;
    public float fireNoiseRadius;
    public float impactNoiseRadius;
    public float bulletSpeed;

    public int GetId()
    {
        return id;
    }
}

[System.Serializable]
public class AmmoDataList : IDataList<AmmoData>
{
    public List<AmmoData> ammos = new List<AmmoData>();

    public List<AmmoData> GetList()
    {
        return ammos;
    }
}
