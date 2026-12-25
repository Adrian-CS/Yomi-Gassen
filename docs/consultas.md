# Rendimiento de las consultas

1.000.000 eventos, 20.000 partidas y 5.000 jugadores en PostgreSQL 17.12,
en un contenedor con la configuración por defecto (4 núcleos). Las consultas de un jugador usan
el que más ha jugado: 1.276 partidas. Los tiempos son planificación más ejecución según `EXPLAIN (ANALYZE, BUFFERS)`,
con 11 repeticiones y los datos ya en memoria.

Se genera con `dotnet run -c Release --project tests/YomiGassen.Benchmarks docs/consultas.md`.

| Consulta | Mediana | Máximo |
| --- | ---: | ---: |
| Clasificación de temporada, primera página | 0,1 ms | 0,3 ms |
| Clasificación de temporada, última página | 0,1 ms | 0,2 ms |
| Clasificación semanal | 16,9 ms | 23,8 ms |
| Clasificación entre amigos | 14,2 ms | 19,9 ms |
| Perfil con rachas | 5,8 ms | 8,8 ms |
| Evolución de la puntuación | 4,7 ms | 7,7 ms |
| Historial, primera página | 4,5 ms | 4,8 ms |
| Historial, página central | 3,6 ms | 4,1 ms |
| Palabras que más se fallan | 28,7 ms | 34,9 ms |
| Refrescar la clasificación (en segundo plano) | 56,4 ms | 78,6 ms |

## Planes de ejecución

### Clasificación de temporada, primera página

```
Limit  (cost=0.28..3.12 rows=50 width=44) (actual time=0.014..0.021 rows=50 loops=1)
  Buffers: shared hit=3
  ->  Index Scan using leaderboard_season_id_row_idx on leaderboard  (cost=0.28..283.91 rows=5000 width=44) (actual time=0.013..0.018 rows=50 loops=1)
        Index Cond: ((season_id = 1) AND ("row" > 0))
        Buffers: shared hit=3
Planning Time: 0.054 ms
Execution Time: 0.034 ms
```

### Clasificación de temporada, última página

```
Limit  (cost=59.67..59.80 rows=50 width=44) (actual time=0.122..0.127 rows=50 loops=1)
  Buffers: shared hit=3
  ->  Sort  (cost=59.67..59.80 rows=50 width=44) (actual time=0.122..0.124 rows=50 loops=1)
        Sort Key: "row"
        Sort Method: quicksort  Memory: 28kB
        Buffers: shared hit=3
        ->  Bitmap Heap Scan on leaderboard  (cost=4.79..58.26 rows=50 width=44) (actual time=0.013..0.018 rows=50 loops=1)
              Recheck Cond: ((season_id = 1) AND ("row" > 4950))
              Heap Blocks: exact=1
              Buffers: shared hit=3
              ->  Bitmap Index Scan on leaderboard_season_id_row_idx  (cost=0.00..4.78 rows=50 width=0) (actual time=0.006..0.006 rows=50 loops=1)
                    Index Cond: ((season_id = 1) AND ("row" > 4950))
                    Buffers: shared hit=2
Planning Time: 0.040 ms
Execution Time: 0.159 ms
```

### Clasificación semanal

```
Limit  (cost=2806.14..2806.26 rows=50 width=48) (actual time=22.966..22.983 rows=50 loops=1)
  Buffers: shared hit=817
  ->  Sort  (cost=2806.14..2818.58 rows=4975 width=48) (actual time=22.964..22.976 rows=50 loops=1)
        Sort Key: ((rank() OVER (?))::integer), mp.player_id
        Sort Method: top-N heapsort  Memory: 29kB
        Buffers: shared hit=817
        ->  WindowAgg  (cost=2466.77..2640.87 rows=4975 width=48) (actual time=20.679..22.333 rows=3390 loops=1)
              Buffers: shared hit=817
              ->  Sort  (cost=2466.75..2479.19 rows=4975 width=48) (actual time=20.663..20.961 rows=3390 loops=1)
                    Sort Key: (round(((sum((mp.rating_after - mp.rating_before))))::double precision)) DESC
                    Sort Method: quicksort  Memory: 329kB
                    Buffers: shared hit=817
                    ->  Hash Join  (cost=2031.26..2161.27 rows=4975 width=48) (actual time=17.996..19.600 rows=3390 loops=1)
                          Hash Cond: (p.id = mp.player_id)
                          Buffers: shared hit=817
                          ->  Seq Scan on players p  (cost=0.00..92.00 rows=5000 width=28) (actual time=0.009..0.509 rows=5000 loops=1)
                                Buffers: shared hit=42
                          ->  Hash  (cost=1969.07..1969.07 rows=4975 width=28) (actual time=17.960..17.968 rows=3390 loops=1)
                                Buckets: 8192  Batches: 1  Memory Usage: 276kB
                                Buffers: shared hit=775
                                ->  HashAggregate  (cost=1919.32..1969.07 rows=4975 width=28) (actual time=16.437..17.229 rows=3390 loops=1)
                                      Group Key: mp.player_id
                                      Batches: 1  Memory Usage: 721kB
                                      Buffers: shared hit=775
                                      ->  Hash Join  (cost=99.00..1857.04 rows=6228 width=24) (actual time=0.562..14.942 rows=6224 loops=1)
                                            Hash Cond: (mp.match_id = m.id)
                                            Buffers: shared hit=775
                                            ->  Seq Scan on match_players mp  (cost=0.00..1548.00 rows=80000 width=40) (actual time=0.004..6.890 rows=80000 loops=1)
                                                  Buffers: shared hit=748
                                            ->  Hash  (cost=79.53..79.53 rows=1557 width=16) (actual time=0.551..0.553 rows=1556 loops=1)
                                                  Buckets: 2048  Batches: 1  Memory Usage: 89kB
                                                  Buffers: shared hit=27
                                                  ->  Index Scan using "IX_matches_ended_at" on matches m  (cost=0.29..79.53 rows=1557 width=16) (actual time=0.018..0.308 rows=1556 loops=1)
                                                        Index Cond: (ended_at >= '2026-12-18 02:34:12.684593+00'::timestamp with time zone)
                                                        Buffers: shared hit=27
Planning:
  Buffers: shared hit=18
Planning Time: 0.517 ms
Execution Time: 23.326 ms
```

### Clasificación entre amigos

```
Limit  (cost=3657.71..3657.84 rows=50 width=48) (actual time=13.548..13.556 rows=7 loops=1)
  Buffers: shared hit=1607
  ->  Sort  (cost=3657.71..3670.15 rows=4975 width=48) (actual time=13.547..13.553 rows=7 loops=1)
        Sort Key: ((rank() OVER (?))::integer), r.player_id
        Sort Method: quicksort  Memory: 25kB
        Buffers: shared hit=1607
        ->  WindowAgg  (cost=3355.65..3492.45 rows=4975 width=48) (actual time=13.532..13.543 rows=7 loops=1)
              Buffers: shared hit=1607
              ->  Sort  (cost=3355.64..3368.07 rows=4975 width=48) (actual time=13.521..13.527 rows=7 loops=1)
                    Sort Key: (round(r.visible)) DESC
                    Sort Method: quicksort  Memory: 25kB
                    Buffers: shared hit=1607
                    ->  Hash Join  (cost=2892.01..3050.16 rows=4975 width=48) (actual time=12.770..13.516 rows=7 loops=1)
                          Hash Cond: (r.player_id = p.id)
                          Buffers: shared hit=1607
                          ->  Hash Join  (cost=2737.51..2870.15 rows=4975 width=44) (actual time=11.732..12.472 rows=7 loops=1)
                                Hash Cond: (r.player_id = other.player_id)
                                Buffers: shared hit=1565
                                ->  Seq Scan on ratings r  (cost=0.00..119.50 rows=5000 width=28) (actual time=0.005..0.394 rows=5000 loops=1)
                                      Filter: (season_id = 1)
                                      Buffers: shared hit=57
                                ->  Hash  (cost=2675.33..2675.33 rows=4975 width=16) (actual time=11.706..11.709 rows=7 loops=1)
                                      Buckets: 8192  Batches: 1  Memory Usage: 65kB
                                      Buffers: shared hit=1508
                                      ->  HashAggregate  (cost=2625.58..2675.33 rows=4975 width=16) (actual time=11.651..11.683 rows=7 loops=1)
                                            Group Key: other.player_id
                                            Batches: 1  Memory Usage: 217kB
                                            Buffers: shared hit=1508
                                            ->  Hash Join  (cost=854.80..2612.85 rows=5092 width=16) (actual time=0.795..11.187 rows=5104 loops=1)
                                                  Hash Cond: (other.match_id = mine.match_id)
                                                  Buffers: shared hit=1508
                                                  ->  Seq Scan on match_players other  (cost=0.00..1548.00 rows=80000 width=32) (actual time=0.005..4.744 rows=80000 loops=1)
                                                        Buffers: shared hit=748
                                                  ->  Hash  (cost=838.94..838.94 rows=1269 width=16) (actual time=0.780..0.782 rows=1276 loops=1)
                                                        Buckets: 2048  Batches: 1  Memory Usage: 76kB
                                                        Buffers: shared hit=760
                                                        ->  Bitmap Heap Scan on match_players mine  (cost=50.25..838.94 rows=1269 width=16) (actual time=0.218..0.651 rows=1276 loops=1)
                                                              Recheck Cond: (player_id = 'd9891012-d532-8a52-67c4-2de89635b9ef'::uuid)
                                                              Heap Blocks: exact=747
                                                              Buffers: shared hit=760
                                                              ->  Bitmap Index Scan on "IX_match_players_player_id_match_id"  (cost=0.00..49.93 rows=1269 width=0) (actual time=0.133..0.133 rows=1276 loops=1)
                                                                    Index Cond: (player_id = 'd9891012-d532-8a52-67c4-2de89635b9ef'::uuid)
                                                                    Buffers: shared hit=13
                          ->  Hash  (cost=92.00..92.00 rows=5000 width=28) (actual time=1.013..1.014 rows=5000 loops=1)
                                Buckets: 8192  Batches: 1  Memory Usage: 361kB
                                Buffers: shared hit=42
                                ->  Seq Scan on players p  (cost=0.00..92.00 rows=5000 width=28) (actual time=0.008..0.432 rows=5000 loops=1)
                                      Buffers: shared hit=42
Planning:
  Buffers: shared hit=36
Planning Time: 0.430 ms
Execution Time: 13.798 ms
```

### Perfil con rachas

```
Nested Loop  (cost=1563.00..1587.11 rows=1 width=53) (actual time=5.098..5.107 rows=1 loops=1)
  Buffers: shared hit=976
  CTE streaks
    ->  HashAggregate  (cost=1537.14..1541.14 rows=400 width=25) (actual time=5.035..5.039 rows=9 loops=1)
          Group Key: ((mp.final_rank = 1)), (row_number() OVER (?) - (row_number() OVER (?)))
          Batches: 1  Memory Usage: 37kB
          Buffers: shared hit=967
          ->  WindowAgg  (cost=1480.06..1511.76 rows=1269 width=33) (actual time=4.653..4.913 rows=1276 loops=1)
                Buffers: shared hit=967
                ->  Sort  (cost=1480.04..1483.21 rows=1269 width=33) (actual time=4.651..4.696 rows=1276 loops=1)
                      Sort Key: m.ended_at, m.id
                      Sort Method: quicksort  Memory: 118kB
                      Buffers: shared hit=967
                      ->  WindowAgg  (cost=1382.92..1414.62 rows=1269 width=33) (actual time=4.165..4.411 rows=1276 loops=1)
                            Buffers: shared hit=967
                            ->  Sort  (cost=1382.90..1386.07 rows=1269 width=25) (actual time=4.158..4.208 rows=1276 loops=1)
                                  Sort Key: ((mp.final_rank = 1)), m.ended_at, m.id
                                  Sort Method: quicksort  Memory: 108kB
                                  Buffers: shared hit=967
                                  ->  Hash Join  (cost=854.80..1317.49 rows=1269 width=25) (actual time=1.180..3.740 rows=1276 loops=1)
                                        Hash Cond: (m.id = mp.match_id)
                                        Buffers: shared hit=967
                                        ->  Seq Scan on matches m  (cost=0.00..407.00 rows=20000 width=24) (actual time=0.007..1.155 rows=20000 loops=1)
                                              Buffers: shared hit=207
                                        ->  Hash  (cost=838.94..838.94 rows=1269 width=18) (actual time=1.160..1.161 rows=1276 loops=1)
                                              Buckets: 2048  Batches: 1  Memory Usage: 79kB
                                              Buffers: shared hit=760
                                              ->  Bitmap Heap Scan on match_players mp  (cost=50.25..838.94 rows=1269 width=18) (actual time=0.224..1.019 rows=1276 loops=1)
                                                    Recheck Cond: (player_id = 'd9891012-d532-8a52-67c4-2de89635b9ef'::uuid)
                                                    Heap Blocks: exact=747
                                                    Buffers: shared hit=760
                                                    ->  Bitmap Index Scan on "IX_match_players_player_id_match_id"  (cost=0.00..49.93 rows=1269 width=0) (actual time=0.162..0.162 rows=1276 loops=1)
                                                          Index Cond: (player_id = 'd9891012-d532-8a52-67c4-2de89635b9ef'::uuid)
                                                          Buffers: shared hit=13
  ->  Nested Loop Left Join  (cost=0.85..24.93 rows=1 width=41) (actual time=0.034..0.039 rows=1 loops=1)
        Buffers: shared hit=9
        ->  Nested Loop Left Join  (cost=0.56..16.61 rows=1 width=37) (actual time=0.023..0.027 rows=1 loops=1)
              Buffers: shared hit=6
              ->  Index Scan using "PK_players" on players p  (cost=0.28..8.30 rows=1 width=29) (actual time=0.010..0.013 rows=1 loops=1)
                    Index Cond: (id = 'd9891012-d532-8a52-67c4-2de89635b9ef'::uuid)
                    Buffers: shared hit=3
              ->  Index Scan using "IX_ratings_player_id" on ratings r  (cost=0.28..8.30 rows=1 width=24) (actual time=0.011..0.012 rows=1 loops=1)
                    Index Cond: (player_id = 'd9891012-d532-8a52-67c4-2de89635b9ef'::uuid)
                    Filter: (season_id = 1)
                    Buffers: shared hit=3
        ->  Index Scan using leaderboard_season_id_player_id_idx on leaderboard l  (cost=0.28..8.30 rows=1 width=20) (actual time=0.010..0.010 rows=1 loops=1)
              Index Cond: ((season_id = 1) AND (player_id = 'd9891012-d532-8a52-67c4-2de89635b9ef'::uuid))
              Buffers: shared hit=3
  ->  Aggregate  (cost=21.01..21.03 rows=1 width=16) (actual time=5.062..5.063 rows=1 loops=1)
        Buffers: shared hit=967
        InitPlan 2
          ->  Limit  (cost=10.00..10.00 rows=1 width=16) (actual time=0.011..0.011 rows=1 loops=1)
                ->  Sort  (cost=10.00..11.00 rows=400 width=16) (actual time=0.009..0.010 rows=1 loops=1)
                      Sort Key: streaks_1.last_at DESC
                      Sort Method: top-N heapsort  Memory: 25kB
                      ->  CTE Scan on streaks streaks_1  (cost=0.00..8.00 rows=400 width=16) (actual time=0.001..0.002 rows=9 loops=1)
        ->  CTE Scan on streaks  (cost=0.00..8.00 rows=400 width=9) (actual time=5.037..5.041 rows=9 loops=1)
              Buffers: shared hit=967
Planning:
  Buffers: shared hit=18
Planning Time: 0.432 ms
Execution Time: 5.302 ms
```

### Evolución de la puntuación

```
Sort  (cost=1476.10..1476.60 rows=200 width=40) (actual time=4.060..4.069 rows=200 loops=1)
  Sort Key: latest.ended_at, latest.id
  Sort Method: quicksort  Memory: 35kB
  Buffers: shared hit=967
  ->  Subquery Scan on latest  (cost=1459.95..1468.45 rows=200 width=40) (actual time=3.958..4.034 rows=200 loops=1)
        Buffers: shared hit=967
        ->  Limit  (cost=1459.95..1460.45 rows=200 width=32) (actual time=3.953..3.974 rows=200 loops=1)
              Buffers: shared hit=967
              ->  Sort  (cost=1459.95..1463.12 rows=1269 width=32) (actual time=3.953..3.961 rows=200 loops=1)
                    Sort Key: m.ended_at DESC, m.id DESC
                    Sort Method: top-N heapsort  Memory: 53kB
                    Buffers: shared hit=967
                    ->  WindowAgg  (cost=1379.75..1405.11 rows=1269 width=32) (actual time=3.372..3.735 rows=1276 loops=1)
                          Buffers: shared hit=967
                          ->  Sort  (cost=1379.73..1382.90 rows=1269 width=32) (actual time=3.366..3.418 rows=1276 loops=1)
                                Sort Key: m.ended_at, m.id
                                Sort Method: quicksort  Memory: 108kB
                                Buffers: shared hit=967
                                ->  Hash Join  (cost=854.80..1314.31 rows=1269 width=32) (actual time=0.696..3.161 rows=1276 loops=1)
                                      Hash Cond: (m.id = mp.match_id)
                                      Buffers: shared hit=967
                                      ->  Seq Scan on matches m  (cost=0.00..407.00 rows=20000 width=24) (actual time=0.003..1.048 rows=20000 loops=1)
                                            Buffers: shared hit=207
                                      ->  Hash  (cost=838.94..838.94 rows=1269 width=24) (actual time=0.684..0.685 rows=1276 loops=1)
                                            Buckets: 2048  Batches: 1  Memory Usage: 86kB
                                            Buffers: shared hit=760
                                            ->  Bitmap Heap Scan on match_players mp  (cost=50.25..838.94 rows=1269 width=24) (actual time=0.145..0.550 rows=1276 loops=1)
                                                  Recheck Cond: (player_id = 'd9891012-d532-8a52-67c4-2de89635b9ef'::uuid)
                                                  Filter: (rating_after IS NOT NULL)
                                                  Heap Blocks: exact=747
                                                  Buffers: shared hit=760
                                                  ->  Bitmap Index Scan on "IX_match_players_player_id_match_id"  (cost=0.00..49.93 rows=1269 width=0) (actual time=0.086..0.087 rows=1276 loops=1)
                                                        Index Cond: (player_id = 'd9891012-d532-8a52-67c4-2de89635b9ef'::uuid)
                                                        Buffers: shared hit=13
Planning:
  Buffers: shared hit=18
Planning Time: 0.194 ms
Execution Time: 4.153 ms
```

### Historial, primera página

```
Nested Loop  (cost=1400.97..2406.96 rows=20 width=83) (actual time=3.681..3.928 rows=20 loops=1)
  Buffers: shared hit=1291
  ->  Limit  (cost=1348.08..1348.13 rows=20 width=45) (actual time=3.633..3.637 rows=20 loops=1)
        Buffers: shared hit=967
        ->  Sort  (cost=1348.08..1351.25 rows=1269 width=45) (actual time=3.632..3.635 rows=20 loops=1)
              Sort Key: m.ended_at DESC, m.id DESC
              Sort Method: top-N heapsort  Memory: 26kB
              Buffers: shared hit=967
              ->  Hash Join  (cost=854.80..1314.31 rows=1269 width=45) (actual time=1.033..3.481 rows=1276 loops=1)
                    Hash Cond: (m.id = mp.match_id)
                    Buffers: shared hit=967
                    ->  Seq Scan on matches m  (cost=0.00..407.00 rows=20000 width=31) (actual time=0.003..1.035 rows=20000 loops=1)
                          Buffers: shared hit=207
                    ->  Hash  (cost=838.94..838.94 rows=1269 width=30) (actual time=0.996..0.997 rows=1276 loops=1)
                          Buckets: 2048  Batches: 1  Memory Usage: 96kB
                          Buffers: shared hit=760
                          ->  Bitmap Heap Scan on match_players mp  (cost=50.25..838.94 rows=1269 width=30) (actual time=0.151..0.800 rows=1276 loops=1)
                                Recheck Cond: (player_id = 'd9891012-d532-8a52-67c4-2de89635b9ef'::uuid)
                                Heap Blocks: exact=747
                                Buffers: shared hit=760
                                ->  Bitmap Index Scan on "IX_match_players_player_id_match_id"  (cost=0.00..49.93 rows=1269 width=0) (actual time=0.087..0.088 rows=1276 loops=1)
                                      Index Cond: (player_id = 'd9891012-d532-8a52-67c4-2de89635b9ef'::uuid)
                                      Buffers: shared hit=13
  ->  Aggregate  (cost=52.89..52.90 rows=1 width=32) (actual time=0.013..0.014 rows=1 loops=20)
        Buffers: shared hit=324
        ->  Sort  (cost=52.86..52.87 rows=4 width=30) (actual time=0.012..0.012 rows=4 loops=20)
              Sort Key: o.final_rank, p.id
              Sort Method: quicksort  Memory: 25kB
              Buffers: shared hit=324
              ->  Nested Loop  (cost=4.73..52.82 rows=4 width=30) (actual time=0.007..0.010 rows=4 loops=20)
                    Buffers: shared hit=324
                    ->  Bitmap Heap Scan on match_players o  (cost=4.45..19.62 rows=4 width=18) (actual time=0.004..0.005 rows=4 loops=20)
                          Recheck Cond: (match_id = m.id)
                          Heap Blocks: exact=24
                          Buffers: shared hit=84
                          ->  Bitmap Index Scan on "PK_match_players"  (cost=0.00..4.45 rows=4 width=0) (actual time=0.003..0.003 rows=4 loops=20)
                                Index Cond: (match_id = m.id)
                                Buffers: shared hit=60
                    ->  Index Scan using "PK_players" on players p  (cost=0.28..8.30 rows=1 width=28) (actual time=0.001..0.001 rows=1 loops=80)
                          Index Cond: (id = o.player_id)
                          Buffers: shared hit=240
Planning:
  Buffers: shared hit=54
Planning Time: 0.704 ms
Execution Time: 4.057 ms
```

### Historial, página central

```
Nested Loop  (cost=1451.75..2457.75 rows=20 width=83) (actual time=2.649..2.810 rows=20 loops=1)
  Buffers: shared hit=1290
  ->  Limit  (cost=1398.86..1398.91 rows=20 width=45) (actual time=2.605..2.609 rows=20 loops=1)
        Buffers: shared hit=970
        InitPlan 1
          ->  Index Scan using "PK_matches" on matches  (cost=0.29..8.30 rows=1 width=24) (actual time=0.009..0.010 rows=1 loops=1)
                Index Cond: (id = '7cad3975-f3a2-ca65-2afe-3e4950b889bb'::uuid)
                Buffers: shared hit=3
        ->  Sort  (cost=1390.56..1391.62 rows=423 width=45) (actual time=2.604..2.606 rows=20 loops=1)
              Sort Key: m.ended_at DESC, m.id DESC
              Sort Method: top-N heapsort  Memory: 26kB
              Buffers: shared hit=970
              ->  Hash Join  (cost=854.80..1379.30 rows=423 width=45) (actual time=1.128..2.526 rows=638 loops=1)
                    Hash Cond: (m.id = mp.match_id)
                    Buffers: shared hit=970
                    ->  Seq Scan on matches m  (cost=0.00..507.00 rows=6667 width=31) (actual time=0.374..1.072 rows=10079 loops=1)
                          Filter: (ROW(ended_at, id) < ROW((InitPlan 1).col1, (InitPlan 1).col2))
                          Rows Removed by Filter: 9921
                          Buffers: shared hit=210
                    ->  Hash  (cost=838.94..838.94 rows=1269 width=30) (actual time=0.741..0.742 rows=1276 loops=1)
                          Buckets: 2048  Batches: 1  Memory Usage: 96kB
                          Buffers: shared hit=760
                          ->  Bitmap Heap Scan on match_players mp  (cost=50.25..838.94 rows=1269 width=30) (actual time=0.153..0.573 rows=1276 loops=1)
                                Recheck Cond: (player_id = 'd9891012-d532-8a52-67c4-2de89635b9ef'::uuid)
                                Heap Blocks: exact=747
                                Buffers: shared hit=760
                                ->  Bitmap Index Scan on "IX_match_players_player_id_match_id"  (cost=0.00..49.93 rows=1269 width=0) (actual time=0.093..0.093 rows=1276 loops=1)
                                      Index Cond: (player_id = 'd9891012-d532-8a52-67c4-2de89635b9ef'::uuid)
                                      Buffers: shared hit=13
  ->  Aggregate  (cost=52.89..52.90 rows=1 width=32) (actual time=0.009..0.009 rows=1 loops=20)
        Buffers: shared hit=320
        ->  Sort  (cost=52.86..52.87 rows=4 width=30) (actual time=0.008..0.008 rows=4 loops=20)
              Sort Key: o.final_rank, p.id
              Sort Method: quicksort  Memory: 25kB
              Buffers: shared hit=320
              ->  Nested Loop  (cost=4.73..52.82 rows=4 width=30) (actual time=0.004..0.007 rows=4 loops=20)
                    Buffers: shared hit=320
                    ->  Bitmap Heap Scan on match_players o  (cost=4.45..19.62 rows=4 width=18) (actual time=0.003..0.003 rows=4 loops=20)
                          Recheck Cond: (match_id = m.id)
                          Heap Blocks: exact=20
                          Buffers: shared hit=80
                          ->  Bitmap Index Scan on "PK_match_players"  (cost=0.00..4.45 rows=4 width=0) (actual time=0.002..0.002 rows=4 loops=20)
                                Index Cond: (match_id = m.id)
                                Buffers: shared hit=60
                    ->  Index Scan using "PK_players" on players p  (cost=0.28..8.30 rows=1 width=28) (actual time=0.001..0.001 rows=1 loops=80)
                          Index Cond: (id = o.player_id)
                          Buffers: shared hit=240
Planning:
  Buffers: shared hit=54
Planning Time: 0.441 ms
Execution Time: 2.929 ms
```

### Palabras que más se fallan

```
Limit  (cost=23863.34..23874.09 rows=20 width=136) (actual time=27.813..29.601 rows=20 loops=1)
  Buffers: shared hit=6867
  ->  Result  (cost=23863.34..24307.85 rows=827 width=136) (actual time=27.811..29.597 rows=20 loops=1)
        Buffers: shared hit=6867
        ->  Sort  (cost=23863.34..23865.41 rows=827 width=136) (actual time=27.777..29.425 rows=20 loops=1)
              Sort Key: ((count(*) FILTER (WHERE jsonb_exists((e.payload -> 'missed'::text), 'd9891012-d532-8a52-67c4-2de89635b9ef'::text)))::integer) DESC, ((count(*))::integer), (max((e.payload ->> 'surface'::text)))
              Sort Method: top-N heapsort  Memory: 35kB
              Buffers: shared hit=6867
              ->  GroupAggregate  (cost=23440.74..23841.33 rows=827 width=136) (actual time=14.060..28.598 rows=3959 loops=1)
                    Group Key: ((e.payload ->> 'wordId'::text))
                    Filter: (count(*) FILTER (WHERE jsonb_exists((e.payload -> 'missed'::text), 'd9891012-d532-8a52-67c4-2de89635b9ef'::text)) > 0)
                    Rows Removed by Filter: 653
                    Buffers: shared hit=6867
                    ->  Gather Merge  (cost=23440.74..23729.69 rows=2481 width=146) (actual time=14.040..20.633 rows=12760 loops=1)
                          Workers Planned: 2
                          Workers Launched: 2
                          Buffers: shared hit=6867
                          ->  Sort  (cost=22440.71..22443.30 rows=1034 width=146) (actual time=10.221..10.611 rows=4253 loops=3)
                                Sort Key: ((e.payload ->> 'wordId'::text)), e.match_id DESC
                                Sort Method: quicksort  Memory: 2072kB
                                Buffers: shared hit=6867
                                Worker 0:  Sort Method: quicksort  Memory: 966kB
                                Worker 1:  Sort Method: quicksort  Memory: 1067kB
                                ->  Nested Loop  (cost=0.71..22388.94 rows=1034 width=146) (actual time=0.045..6.040 rows=4253 loops=3)
                                      Buffers: shared hit=6835
                                      ->  Parallel Index Only Scan Backward using "PK_match_players" on match_players mp  (cost=0.42..5861.59 rows=529 width=16) (actual time=0.023..2.229 rows=425 loops=3)
                                            Index Cond: (player_id = 'd9891012-d532-8a52-67c4-2de89635b9ef'::uuid)
                                            Heap Fetches: 1276
                                            Buffers: shared hit=2524
                                      ->  Index Scan using "IX_match_events_match_id" on match_events e  (cost=0.29..31.22 rows=2 width=114) (actual time=0.003..0.007 rows=10 loops=1276)
                                            Index Cond: (match_id = mp.match_id)
                                            Filter: (payload ? 'missed'::text)
                                            Buffers: shared hit=4311
        SubPlan 1
          ->  ProjectSet  (cost=0.00..0.52 rows=100 width=32) (actual time=0.005..0.007 rows=1 loops=20)
                ->  Result  (cost=0.00..0.01 rows=1 width=0) (actual time=0.000..0.000 rows=1 loops=20)
Planning:
  Buffers: shared hit=40
Planning Time: 0.431 ms
Execution Time: 29.891 ms
```
