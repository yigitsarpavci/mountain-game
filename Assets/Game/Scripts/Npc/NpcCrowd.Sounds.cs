using System.Collections.Generic;
using UnityEngine;

namespace Mountain
{
    public partial class NpcCrowd
    {
        public enum Doing { Nothing, Skiing, Walking, Talking, Sitting }

        /// <summary>Someone near enough to be heard, and what at.</summary>
        public struct Heard
        {
            public Transform body;
            public Doing doing;
            public float speed;
        }

        readonly Dictionary<Transform, Person> byBody = new();

        /// <summary>Everyone within earshot of a place.</summary>
        public void Listen(Vector3 ear, float within, List<Heard> into)
        {
            float within2 = within * within;
            foreach (var p in people)
            {
                if (p.away || !p.body.gameObject.activeInHierarchy || (p.body.position - ear).sqrMagnitude > within2) continue;
                var doing = p.role switch
                {
                    Role.Skier => p.speed > 0.8f ? Doing.Skiing : Doing.Nothing,
                    Role.Walker => p.gait > 0.15f ? Doing.Walking : Doing.Nothing,
                    Role.Chatter => Doing.Talking,
                    Role.Sitter => Doing.Sitting,
                    _ => Doing.Nothing
                };
                if (doing == Doing.Nothing) continue;
                byBody[p.body] = p;
                into.Add(new Heard { body = p.body, doing = doing, speed = p.speed });
            }
        }

        /// <summary>Which step a walker heard of is on: it changes as a boot comes down.</summary>
        public int StepOf(Transform body) => byBody.TryGetValue(body, out var p) ? p.lastStep : 0;
    }
}
