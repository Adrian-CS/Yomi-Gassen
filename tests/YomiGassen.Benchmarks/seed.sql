-- Un trimestre de juego: 5.000 jugadores, 20.000 partidas clasificatorias de 4 y un millón de eventos.
-- La semilla fija hace que dos mediciones usen los mismos datos.
select setseed(0.42);

insert into seasons (id, name, starts_at, ends_at) values (@season, 'medición', now() - interval '90 days', now());

insert into players (id, display_name)
select md5('player' || i)::uuid, 'Jugador ' || i from generate_series(0, 4999) i;

insert into matches (id, mode, settings, season_id, started_at, ended_at)
select md5('match' || i)::uuid, 'ranked', '{}', @season, at - interval '2 minutes', at
from (select i, now() - i * interval '90 days' / 20000 as at from generate_series(0, 19999) i) m;

-- Unos juegan mucho más que otros; el jugador 0, en una de cada veinte partidas como mínimo.
insert into match_players (match_id, player_id, final_rank, score, rating_before, rating_after)
select md5('match' || i)::uuid, md5('player' || (first + seat * 1237) % 5000)::uuid, seat + 1, 1500 - seat * 200,
       before, before + (1.5 - seat) * 10 + random() * 5
from (select i, case when i % 20 = 0 then 0 else floor(5000 * random() ^ 2)::int end as first from generate_series(0, 19999) i) m
cross join generate_series(0, 3) seat
cross join lateral (select 800 + random() * 800 + seat * 0 as before) r;

insert into ratings (season_id, player_id, rating, deviation, volatility, games)
select @season, md5('player' || i)::uuid, 1200 + random() * 800, 50 + random() * 200, 0.06, 1 + floor(random() * 100)::int
from generate_series(0, 4999) i;

-- 10 rondas de 5 eventos por partida.
insert into match_events (match_id, seq, at_ms, type, player_id, payload)
select mp.match_id, round * 5 + kind + 1, round * 12000 + kind * 2000,
       (array['round_started', 'answer', 'solved', 'answer', 'round_ended'])[kind + 1],
       case when kind in (1, 2, 3) then mp.players[1 + kind % 4] end,
       case kind
         when 0 then jsonb_build_object('roundNumber', round + 1, 'wordId', word, 'surface', '語' || word, 'level', 1 + word % 6)
         when 2 then jsonb_build_object('order', 1, 'points', 200)
         when 4 then jsonb_build_object(
           'wordId', word, 'surface', '語' || word, 'readings', jsonb_build_array('ことば' || word), 'meaningEn', 'word ' || word,
           'missed', to_jsonb(mp.players[2 + word % 2 : 4]), 'standings', '[]'::jsonb)
         else jsonb_build_object('answer', 'ことば', 'correct', kind = 1)
       end
from (select match_id, array_agg(player_id order by md5(player_id::text || match_id::text)) as players from match_players group by match_id) mp
cross join generate_series(0, 9) round
cross join lateral (select floor(random() * 5000)::int + round * 0 + length(mp.match_id::text) * 0 as word) w
cross join generate_series(0, 4) kind;

refresh materialized view leaderboard;
