use super::{Frame, View};
use std::collections::VecDeque;

// Filtro bicúbico Catmull-Rom separable. Al reducir, ensanchar el soporte para
// que las líneas finas no desaparezcan según la fase de muestreo.
fn cubic(x: f64) -> f64 {
    if x < 1. {
        1. + x * x * (1.5 * x - 2.5)
    } else if x < 2. {
        2. + x * (-4. + x * (2.5 - 0.5 * x))
    } else {
        0.
    }
}

pub(super) struct Axis {
    starts: Vec<usize>,
    offsets: Vec<usize>,
    weights: Vec<f32>,
}
impl Axis {
    pub fn new(src: i32, dst: i32, origin: f64, extent: i32, scale: f64, fill: bool) -> Self {
        let step = extent as f64 / dst as f64 / scale;
        let radius = step.max(1.);
        let mut a = Self {
            starts: vec![],
            offsets: vec![0],
            weights: vec![],
        };
        for i in 0..dst {
            let pos = origin / scale + (i as f64 + 0.5) * step;
            let mut first = 0;
            if fill || (0.0..src as f64).contains(&pos) {
                let center = pos - 0.5;
                first = ((center - 2. * radius).floor() as i32 + 1).clamp(0, src - 1);
                let end = ((center + 2. * radius).ceil() as i32).clamp(1, src);
                let start = a.weights.len();
                let mut sum = 0.;
                for j in first..end {
                    let weight = cubic((j as f64 - center).abs() / radius) as f32;
                    a.weights.push(weight);
                    sum += weight;
                }
                for value in &mut a.weights[start..] {
                    *value /= sum;
                }
            }
            a.starts.push(first as usize);
            a.offsets.push(a.weights.len());
        }
        a
    }
    fn at(&self, i: usize) -> (usize, &[f32]) {
        (
            self.starts[i],
            &self.weights[self.offsets[i]..self.offsets[i + 1]],
        )
    }
}
type Pixel = [f32; 4];

pub(super) struct Rows<'a> {
    pub input: &'a [u8],
    pub src: Frame,
    pub dst: Frame,
    pub x: &'a Axis,
    pub y: &'a Axis,
    pub view: View,
}
impl Rows<'_> {
    fn horizontal<const N: usize>(&self, j: usize, line: &mut [Pixel]) {
        let row = &self.input[j * self.src.stride as usize..][..self.src.width as usize * N];
        for (i, out) in line.iter_mut().enumerate() {
            let (first, taps) = self.x.at(i);
            let mut v = [0.; 4];
            for (px, &weight) in row[first * N..(first + taps.len()) * N]
                .as_chunks::<N>()
                .0
                .iter()
                .zip(taps)
            {
                let w = if N == 4 {
                    weight * (px[3] as f32 / 255.)
                } else {
                    weight
                };
                v[0] += w * px[0] as f32;
                v[1] += w * px[1] as f32;
                v[2] += w * px[2] as f32;
                v[3] += w;
            }
            *out = v;
        }
    }

    pub fn draw(&self, offset: usize, chunk: &mut [u8]) {
        let width = self.dst.width as usize;
        let blank = || vec![[0.; 4]; width];
        let mut sum = blank();
        let mut cache: VecDeque<(usize, Vec<Pixel>)> = VecDeque::new();
        let mut spare = Vec::new();
        let v = self.view;
        let contrast = 1. + v.contrast as f32 / 100.;
        let sat = 1. + v.saturation as f32 / 100.;
        let lift = (1. - contrast) * 127.5 + v.brightness as f32 * 1.275;
        let warmth = v.warmth as f32 * 0.6375;
        let edited = (v.contrast | v.saturation | v.brightness | v.warmth) != 0;
        for (i, row) in chunk.chunks_exact_mut(self.dst.stride as usize).enumerate() {
            let (first, taps) = self.y.at(offset + i);
            row.fill(0);
            if taps.is_empty() {
                continue;
            }
            sum.fill([0.; 4]);
            while cache.front().is_some_and(|c| c.0 < first) {
                spare.push(cache.pop_front().unwrap().1);
            }
            // Limitar las filas retenidas cuando se reduce una foto grande a miniatura.
            let keep = taps.len() <= 16 && width * taps.len() <= 262144;
            for (k, &w) in taps.iter().enumerate() {
                let j = first + k;
                if cache.back().is_none_or(|c| c.0 < j) {
                    let mut line = spare.pop().unwrap_or_else(blank);
                    if self.src.channels == 4 {
                        self.horizontal::<4>(j, &mut line)
                    } else {
                        self.horizontal::<3>(j, &mut line)
                    }
                    cache.push_back((j, line));
                }
                let line = &cache[j - cache[0].0].1;
                for (s, x) in sum.iter_mut().zip(line) {
                    for c in 0..4 {
                        s[c] += x[c] * w;
                    }
                }
                if !keep {
                    spare.push(cache.pop_front().unwrap().1);
                }
            }
            for (px, &[b, g, r, a]) in row[..width * 3].as_chunks_mut::<3>().0.iter_mut().zip(&sum)
            {
                let values = if edited {
                    let base =
                        contrast * (1. - sat) * (0.0722 * b + 0.7152 * g + 0.2126 * r) + lift * a;
                    let c = contrast * sat;
                    [
                        b * c + base - warmth * a,
                        g * c + base,
                        r * c + base + warmth * a,
                    ]
                } else {
                    [b, g, r]
                };
                for c in 0..3 {
                    px[c] = (values[c] + 0.5) as u8;
                }
            }
        }
    }
}
