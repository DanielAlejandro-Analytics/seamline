//! Motor de encuadre de Wallpaper Align. Coordenadas de pantalla en unidades lógicas.
//! La frontera nativa está aislada en ffi.rs. Los píxeles son BGR o BGRA sin premultiplicar.
mod ffi;
mod filter;
use filter::Axis;

#[repr(C)]
#[derive(Clone, Copy, Debug)]
pub struct Frame {
    pub width: i32,
    pub height: i32,
    pub stride: i32,
    pub channels: i32,
}
impl Frame {
    pub fn len_bytes(self) -> Option<usize> {
        if !(1..=65536).contains(&self.width)
            || !(1..=65536).contains(&self.height)
            || !matches!(self.channels, 3 | 4)
            || self.stride < self.width * self.channels
        {
            return None;
        }
        (self.stride as usize)
            .checked_mul(self.height as usize)
            .filter(|&n| n <= isize::MAX as usize)
    }
}

#[repr(C)]
#[derive(Clone, Copy, Debug)]
pub struct View {
    pub canvas_w: i32,
    pub canvas_h: i32,
    pub left: i32,
    pub top: i32,
    pub width: i32,
    pub height: i32,
    pub fit: i32,
    pub vertical: f32,
    pub horizontal: f32,
    pub zoom: f32,
    pub native_scale: f32,
    pub brightness: i32,
    pub contrast: i32,
    pub saturation: i32,
    pub warmth: i32,
}
impl View {
    pub fn full(w: i32, h: i32) -> Self {
        Self {
            canvas_w: w,
            canvas_h: h,
            left: 0,
            top: 0,
            width: w,
            height: h,
            fit: 0,
            vertical: 0.5,
            horizontal: 0.,
            zoom: 1.,
            native_scale: 1.,
            brightness: 0,
            contrast: 0,
            saturation: 0,
            warmth: 0,
        }
    }
    fn valid(self) -> bool {
        self.left >= 0
            && self.top >= 0
            && self.width > 0
            && self.height > 0
            && self
                .left
                .checked_add(self.width)
                .is_some_and(|v| v <= self.canvas_w)
            && self
                .top
                .checked_add(self.height)
                .is_some_and(|v| v <= self.canvas_h)
            && (0..=2).contains(&self.fit)
            && (0.0..=1.0).contains(&self.vertical)
            && (-1.5..=1.5).contains(&self.horizontal)
            && (1.0..=4.0).contains(&self.zoom)
            && self.native_scale.is_finite()
            && self.native_scale > 0.
            && [self.brightness, self.contrast, self.saturation, self.warmth]
                .iter()
                .all(|x| (-100..=100).contains(x))
    }
    fn axes(self, src: Frame, dst: Frame) -> (Axis, Axis) {
        let (w, h) = (self.canvas_w as f64, self.canvas_h as f64);
        let (sx, sy) = (w / src.width as f64, h / src.height as f64);
        let (shift, zoom) = (self.horizontal as f64, self.zoom as f64);
        let scale = match self.fit {
            0 => (sx.max(sy) * zoom).max(sx * (1. + 2. * shift.abs())),
            1 => sx.min(sy) * zoom,
            _ => self.native_scale as f64 * zoom,
        };
        let (dw, dh) = (src.width as f64 * scale, src.height as f64 * scale);
        let mut x = (w - dw) * 0.5 + shift * w;
        if self.fit == 0 {
            x = x.min(0.).max(w - dw);
        }
        let y = (h - dh) * if dh > h { self.vertical as f64 } else { 0.5 };
        // Se proyectan los centros de píxel de cada monitor al mismo original.
        // El marco ocupa coordenadas del lienzo, pero nunca se rasteriza.
        (
            Axis::new(
                src.width,
                dst.width,
                self.left as f64 - x,
                self.width,
                scale,
                self.fit == 0,
            ),
            Axis::new(
                src.height,
                dst.height,
                self.top as f64 - y,
                self.height,
                scale,
                self.fit == 0,
            ),
        )
    }
}

#[derive(Debug, PartialEq)]
pub enum Error {
    Buffer,
    View,
}

pub fn render(
    input: &[u8],
    src: Frame,
    output: &mut [u8],
    dst: Frame,
    view: View,
) -> Result<(), Error> {
    if src.len_bytes() != Some(input.len())
        || dst.len_bytes() != Some(output.len())
        || dst.channels != 3
    {
        return Err(Error::Buffer);
    }
    if !view.valid() {
        return Err(Error::View);
    }
    let (x, y) = view.axes(src, dst);
    let workers = if i64::from(dst.width) * i64::from(dst.height) > 180000 {
        std::thread::available_parallelism()
            .map_or(1, usize::from)
            .min(8)
    } else {
        1
    };
    let rows = (dst.height as usize).div_ceil(workers);
    let run = |offset, chunk: &mut [u8]| {
        filter::Rows {
            input,
            src,
            dst,
            x: &x,
            y: &y,
            view,
        }
        .draw(offset, chunk)
    };
    if workers == 1 {
        run(0, output)
    } else {
        std::thread::scope(|scope| {
            for (i, chunk) in output.chunks_mut(rows * dst.stride as usize).enumerate() {
                let draw = &run;
                scope.spawn(move || draw(i * rows, chunk));
            }
        });
    }
    Ok(())
}
