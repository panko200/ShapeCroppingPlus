using SharpGen.Runtime;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Exo;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Player.Video.Effects; // DrawingEffect用
using YukkuriMovieMaker.Plugin;
using YukkuriMovieMaker.Plugin.Effects;
using YukkuriMovieMaker.Plugin.Shape;
using YukkuriMovieMaker.Project;
using YukkuriMovieMaker.Project.Items;
using YukkuriMovieMaker.Settings;
using YukkuriMovieMaker.Shape;

namespace ShapeCroppingPlus
{
    [VideoEffect("図形切り抜き（拡張）", ["合成"], ["mask", "ShapeCroppingPlus", "拡張マスク"], false, true)]
    public class AdvancedMaskEffect : VideoEffectBase, IFileItem, IResourceItem
    {
        private Type shapeType = PluginLoader.GetPrimaryPluginType<IShapePlugin>();
        private IShapeParameter shapeParameter = new RectangleShapeParameter(null);
        private bool invertMask;
        private Type oldShapeType;
        private ImmutableList<IVideoEffect> effects = ImmutableList<IVideoEffect>.Empty;

        public override string Label => "拡張マスク"; 
        [Display(GroupName = "マスク設定", Name = "X", Description = "マスクのX座標", Order = 100)]
        [AnimationSlider("F1", "px", -500.0, 500.0)]
        public Animation X { get; } = new Animation(0.0, -100000.0, 100000.0); 
        [Display(GroupName = "マスク設定", Name = "Y", Description = "マスクのY座標", Order = 100)]
        [AnimationSlider("F1", "px", -500.0, 500.0)]
        public Animation Y { get; } = new Animation(0.0, -100000.0, 100000.0); 
        [Display(GroupName = "マスク設定", Name = "不透明度", Description = "マスクの不透明度", Order = 100)]
        [AnimationSlider("F1", "%", 0.0, 100.0)]
        public Animation Opacity { get; } = new Animation(100.0, 0.0, 100.0); 
        [Display(GroupName = "マスク設定", Name = "角度", Description = "マスクの角度", Order = 100)]
        [AnimationSlider("F1", "°", -360.0, 360.0)]
        public Animation Angle { get; } = new Animation(0.0, -100000.0, 100000.0); 
        [Display(GroupName = "マスク設定", Name = "図形の種類", Description = "マスクの図形の種類", Order = 100)]
        [MaskShapeTypeComboBox]
        public Type ShapeType
        {
            get => this.shapeType;
            set => this.Set(ref this.shapeType, value);
        }
        [Display(GroupName = "マスク設定", Order = 100, AutoGenerateField = true)]
        public IShapeParameter ShapeParameter
        {
            get => this.shapeParameter;
            set => this.Set(ref this.shapeParameter, value);
        }
        [Display(GroupName = "マスク設定", Name = "ぼかし", Description = "マスクの境界のぼかし", Order = 200)]
        [AnimationSlider("F1", "px", 0.0, 50.0)]
        public Animation Blur { get; } = new Animation(0.0, 0.0, 250.0); 
        [Display(GroupName = "マスク設定", Name = "マスク反転", Description = "マスクを反転する", Order = 200)]
        [ToggleSlider]
        public bool InvertMask
        {
            get => this.invertMask;
            set => this.Set(ref this.invertMask, value);
        }
        [Display(GroupName = "マスク内エフェクト", Name = "", Description = "マスクの形状に適用するエフェクト", Order = 200)]
        [VideoEffectSelector(PropertyEditorSize = PropertyEditorSize.FullWidth)]
        public ImmutableList<IVideoEffect> Effects
        {
            get => this.effects;
            set => this.Set(ref this.effects, value);
        }

        public override IEnumerable<string> CreateExoVideoFilters(int keyFrameIndex, ExoOutputDescription exoOutputDescription)
        {
            return this.ShapeParameter?.CreateMaskExoFilter(keyFrameIndex, exoOutputDescription, new ShapeMaskExoOutputDescription(this.IsEnabled, this.X, this.Y, this.Angle, this.Blur, this.InvertMask)) ?? [];
        }

        public override IVideoEffectProcessor CreateVideoEffect(IGraphicsDevicesAndContext devices)
        {
            return new AdvancedMaskEffectProcessor(devices, this);
        }

        protected override IEnumerable<IAnimatable> GetAnimatables()
        {
            return [X, Y, Opacity, Angle, Blur, ShapeParameter, .. Effects];
        }

        public override void BeginEdit()
        {
            this.oldShapeType = this.ShapeType;
            base.BeginEdit();
        }

        public override async ValueTask EndEditAsync()
        {
            if (this.ShapeParameter == null || this.oldShapeType != this.ShapeType)
                this.ShapeParameter = ShapeFactory.GetPlugin(this.ShapeType).CreateShapeParameter(this.ShapeParameter?.GetSharedData());
            await base.EndEditAsync();
        }

        public override IEnumerable<string> GetFiles()
        {
            foreach (var file in base.GetFiles()) yield return file;
            if (this.ShapeParameter is IFileItem fileItem)
                foreach (var file in fileItem.GetFiles()) yield return file;
            if (this.Effects != null)
            {
                foreach (var effect in this.Effects)
                    if (effect is IFileItem item)
                        foreach (var file in item.GetFiles()) yield return file;
            }
        }

        public override void ReplaceFile(string from, string to)
        {
            base.ReplaceFile(from, to);
            if (this.ShapeParameter is IFileItem fileItem) fileItem.ReplaceFile(from, to);
            if (this.Effects != null)
            {
                foreach (var effect in this.Effects)
                    if (effect is IFileItem item) item.ReplaceFile(from, to);
            }
        }

        public override IEnumerable<TimelineResource> GetResources()
        {
            foreach (var res in base.GetResources()) yield return res;
            if (this.ShapeParameter is IResourceItem resItem)
                foreach (var res in resItem.GetResources()) yield return res;
            if (TimelineResource.TryCreateFromPlugin(this.ShapeType, out var resource)) yield return resource;
            if (this.Effects != null)
            {
                foreach (var effect in this.Effects)
                    if (effect is IResourceItem item)
                        foreach (var res in item.GetResources()) yield return res;
            }
        }
    }

    internal class AdvancedMaskEffectProcessor : IVideoEffectProcessor
    {
        private readonly IGraphicsDevicesAndContext devices;
        private readonly AdvancedMaskEffect item;
        private readonly DisposeCollector disposer = new();

        private ID2D1Image input;

        private IShapeSource shapeSource;
        private IShapeParameter shapeParameter;

        private VideoEffectChain effectChain;

        private GaussianBlur blurEffect;
        private AffineTransform2D transformEffect;
        private Vortice.Direct2D1.Effects.Opacity opacityEffect;
        private Composite compositeEffect;

        public ID2D1Image Output { get; }

        public AdvancedMaskEffectProcessor(IGraphicsDevicesAndContext devices, AdvancedMaskEffect item)
        {
            this.devices = devices;
            this.item = item;

            var context = devices.DeviceContext;

            this.effectChain = new VideoEffectChain(devices);
            this.disposer.Collect(this.effectChain);

            this.blurEffect = new GaussianBlur(context);
            this.disposer.Collect(this.blurEffect);

            this.transformEffect = new AffineTransform2D(context);
            this.disposer.Collect(this.transformEffect);

            this.opacityEffect = new Vortice.Direct2D1.Effects.Opacity(context);
            this.disposer.Collect(this.opacityEffect);

            this.compositeEffect = new Composite(context);
            this.compositeEffect.InputCount = 2;
            this.disposer.Collect(this.compositeEffect);

            this.Output = this.compositeEffect.Output;
            this.disposer.Collect(this.Output);
        }

        public void SetInput(ID2D1Image input)
        {
            this.input = input;
            this.compositeEffect.SetInput(0, input, true);
        }

        public void ClearInput()
        {
            this.input = null;
            this.compositeEffect.SetInput(0, null, true);
            this.compositeEffect.SetInput(1, null, true);
            this.blurEffect.SetInput(0, null, true);
            this.transformEffect.SetInput(0, null, true);
            this.opacityEffect.SetInput(0, null, true);
            this.effectChain.ClearInput();
        }

        public void Dispose()
        {
            this.ClearInput();
            this.disposer.Dispose();
        }

        public DrawDescription Update(EffectDescription effectDescription)
        {
            int frame1 = effectDescription.ItemPosition.Frame;
            int frame2 = effectDescription.ItemDuration.Frame;
            int fps = effectDescription.FPS;

            double x = item.X.GetValue(frame1, frame2, fps);
            double y = item.Y.GetValue(frame1, frame2, fps);
            double opacity = item.Opacity.GetValue(frame1, frame2, fps) / 100.0;
            double angle = item.Angle.GetValue(frame1, frame2, fps);
            double blur = item.Blur.GetValue(frame1, frame2, fps);
            bool invertMask = item.InvertMask;
            IShapeParameter currentShapeParam = item.ShapeParameter;

            // 形状のソースが変更されたら作り直す
            if (this.shapeSource == null || this.shapeParameter != currentShapeParam)
            {
                if (this.shapeSource != null) this.disposer.RemoveAndDispose(ref this.shapeSource);
                this.shapeParameter = currentShapeParam;
                this.shapeSource = currentShapeParam.CreateShapeSource(this.devices);
                this.disposer.Collect(this.shapeSource);
            }

            this.shapeSource.Update(effectDescription);

            // 子エフェクトの更新
            this.effectChain.VideoEffects = item.Effects.ToList();
            this.effectChain.SetInput(this.shapeSource.Output);

            // 子エフェクトには「中心・無変形」のDrawDescriptionを渡して計算させる
            var baseDrawDesc = effectDescription.DrawDescription with
            {
                Draw = Vector3.Zero,
                CenterPoint = Vector2.Zero,
                Zoom = Vector2.One,
                Rotation = Vector3.Zero,
                Camera = Matrix4x4.Identity,
                ZoomInterpolationMode = (Vortice.Direct2D1.InterpolationMode)SettingsBase<YMMSettings>.Default.GetZoomMode(),
                Opacity = 1,
                Invert = false,
                Controllers = ImmutableList<VideoEffectController>.Empty,
            };

            var baseEffectDesc = effectDescription with
            {
                DrawDescription = baseDrawDesc
            };

            this.effectChain.Update(baseEffectDesc);

            ID2D1Image maskImage = this.effectChain.Output ?? this.shapeSource.Output;

            // ぼかし処理
            if (blur > 0.0)
            {
                this.blurEffect.StandardDeviation = (float)(blur / 2.0);
                this.blurEffect.SetInput(0, maskImage, true);
                maskImage = this.blurEffect.Output;
            }

            // 回転と座標移動（親である拡張マスク自身のパラメータを適用）
            var radians = (float)(angle * Math.PI / 180.0);
            this.transformEffect.TransformMatrix = Matrix3x2.CreateRotation(radians) * Matrix3x2.CreateTranslation((float)x, (float)y);
            this.transformEffect.SetInput(0, maskImage, true);
            maskImage = this.transformEffect.Output;

            // 不透明度
            if (opacity < 1.0)
            {
                this.opacityEffect.Value = (float)opacity;
                this.opacityEffect.SetInput(0, maskImage, true);
                maskImage = this.opacityEffect.Output;
            }

            // 合成（切り抜き）
            this.compositeEffect.Mode = invertMask ? CompositeMode.DestinationOut : CompositeMode.DestinationIn;
            this.compositeEffect.SetInput(1, maskImage, true);

            // プレビュー画面でのドラッグコントローラー（座標ハンドル）
            var effectController = new VideoEffectController(item, [
                new ControllerPoint(new Vector3((float)x, (float)y, 0.0f), arg =>
                {
                    item.X.AddToEachValues(arg.Delta.X);
                    item.Y.AddToEachValues(arg.Delta.Y);
                })
            ]);

            var drawDescription = effectDescription.DrawDescription;
            var controllers = new List<VideoEffectController>(drawDescription.Controllers) { effectController };

            return effectDescription.DrawDescription with
            {
                Controllers = [.. controllers]
            };
        }
    }

    // てとらさんの実装を移植したエフェクトチェーン
    internal class VideoEffectChain : IDisposable
    {
        private readonly IGraphicsDevicesAndContext devices;
        private ID2D1Image input;
        private List<IVideoEffect> oldVideoEffects;
        private readonly Dictionary<IVideoEffect, IVideoEffectProcessor> processors = new();

        public List<IVideoEffect> VideoEffects { get; set; }

        private readonly DisposeCollector disposer = new();
        private readonly AffineTransform2D wrap;
        private readonly DrawingEffect drawingEffect;

        public ID2D1Image Output { get; }

        public VideoEffectChain(IGraphicsDevicesAndContext devices)
        {
            this.devices = devices;

            wrap = new AffineTransform2D(devices.DeviceContext);
            disposer.Collect(wrap);

            Output = wrap.Output;
            disposer.Collect(Output);

            drawingEffect = new DrawingEffect(devices);
            disposer.Collect(drawingEffect);
        }

        public void Update(EffectDescription effectDescription)
        {
            if (VideoEffects is null) throw new InvalidOperationException("VideoEffects is null");

            var effects = new List<IVideoEffect>();
            foreach (var effect in VideoEffects)
            {
                if (!effect.IsEnabled) continue;
                effects.Add(effect);
            }

            if (oldVideoEffects is not null)
            {
                foreach (var oldVideoEffect in oldVideoEffects)
                {
                    if (!effects.Contains(oldVideoEffect) && processors.TryGetValue(oldVideoEffect, out var p))
                    {
                        p.ClearInput();
                        p.Dispose();
                        processors.Remove(oldVideoEffect);
                    }
                }
            }

            var image = input;
            var desc = effectDescription;

            foreach (var effect in effects)
            {
                IVideoEffectProcessor processor;
                if (processors.TryGetValue(effect, out var p))
                {
                    processor = p;
                }
                else
                {
                    processor = effect.CreateVideoEffect(devices);
                    processors[effect] = processor;
                }

                processor.SetInput(image);
                desc = desc with
                {
                    DrawDescription = processor.Update(desc)
                };

                image = processor.Output;
            }

            // DrawingEffectを使って、子エフェクトで指定された「座標」や「拡大」などの変形を画像自体に焼き込む
            drawingEffect.SetInput(image);
            drawingEffect.Update(desc);
            image = drawingEffect.Output;

            wrap.SetInput(0, image, true);

            oldVideoEffects = effects;
        }

        public void SetInput(ID2D1Image input)
        {
            this.input = input;
        }

        public void ClearInput()
        {
            wrap.SetInput(0, null, true);

            foreach (var processor in processors.Values)
            {
                processor.ClearInput();
            }
            drawingEffect.ClearInput();
            this.input = null;
        }

        public void Dispose()
        {
            ClearInput();
            disposer.Dispose();
            foreach (var processor in processors.Values)
            {
                processor.Dispose();
            }
            processors.Clear();
        }
    }
}