import tensorflow as tf
import numpy as np
import json
import textwrap
import os

from tensorflow import keras
from tqdm.keras import TqdmCallback

class NNTraining():
    def __init__(self, inputFile, outputFile, labelKey="output"):
        path = 'data/'
        self.inputFile = path + inputFile
        self.outputFile = path + outputFile
        self.labelKey = labelKey
        pass
        
    def printToLines(self, prefix, values, suffix):
        longstr = prefix + ', '.join(('%ff' % v) for v in values) + suffix
        return textwrap.wrap(longstr, 250)

    def loadData(self):
        inputs = []
        outputs = []
        
        # 載入主訓練數據文件
        if os.path.exists(self.inputFile):
            with open(self.inputFile) as file:
                training_sets = json.load(file)
                for elem in training_sets["dataset"]:
                    inputs.append(elem["input"])
                    outputs.append(elem[self.labelKey])
            print("Loaded main training data: %d samples" % len(inputs))
        else:
            print("Warning: Main training data file not found: %s" % self.inputFile)
        
        # 自動合併用戶修正數據
        correctionsDir = os.path.join(os.path.dirname(self.inputFile), "user-corrections")
        if os.path.exists(correctionsDir):
            correctionsFile = os.path.join(correctionsDir, "ml-triad-corrections.json")
            if os.path.exists(correctionsFile):
                with open(correctionsFile) as file:
                    corrections = json.load(file)
                    correctionCount = len(corrections["dataset"])
                    for elem in corrections["dataset"]:
                        inputs.append(elem["input"])
                        outputs.append(elem[self.labelKey])
                    print("Merged user corrections: %d samples" % correctionCount)
            else:
                print("No user correction data found")
        
        print("Total training samples: %d" % len(inputs))
        
        if len(inputs) == 0:
            raise ValueError("No training data found! Please ensure ml-triad.json exists in the data directory.")
        
        return inputs, outputs
        

    def writeCodeFile(self, model, codeSuffix):
        lines = []

        for i in range(len(model.layers)):
            layer = model.layers[i]
            print('Layer[%i]:' % i)
            
            # TensorFlow 2.x+ API 兼容性處理 - 這些信息僅用於調試
            try:
                # 嘗試獲取形狀信息（可選，僅用於調試）
                if hasattr(layer, 'input_shape'):
                    print('  input_shape:', layer.input_shape)
                elif hasattr(layer, 'input') and layer.input is not None:
                    try:
                        input_shape = layer.input.shape
                        print('  input_shape:', input_shape)
                    except:
                        pass
            except:
                pass
            
            try:
                if hasattr(layer, 'output_shape'):
                    print('  output_shape:', layer.output_shape)
                elif hasattr(layer, 'output') and layer.output is not None:
                    try:
                        output_shape = layer.output.shape
                        print('  output_shape:', output_shape)
                    except:
                        pass
            except:
                pass
            
            weights = layer.get_weights()
            for w in weights:
                print('  w.shape:', w.shape)
            print('  use_bias:', layer.use_bias)
            print('  activation:', layer.activation)

            if (len(weights) == 2 and layer.use_bias):
                listWeights = np.reshape(weights[0], -1)
                listBias = np.reshape(weights[1], -1)
                lines += self.printToLines('Layer%s%iW = new float[]{' % (codeSuffix, i), listWeights, '};')
                lines += self.printToLines('Layer%s%iB = new float[]{' % (codeSuffix, i), listBias, '};')

        with open(self.outputFile, "w") as file:
            for line in lines:
                file.write(line)
                file.write("\n")


    def loadExistingWeights(self):
        """Load existing weights from current-weights.json for incremental learning"""
        weights_file = os.path.join(os.path.dirname(self.inputFile), 'current-weights.json')
        if os.path.exists(weights_file):
            try:
                with open(weights_file, 'r', encoding='utf-8') as f:
                    weights = json.load(f)
                print("Loaded existing weights from: %s" % weights_file)
                return weights
            except Exception as e:
                print("Warning: Failed to load existing weights: %s" % str(e))
                return None
        else:
            print("No existing weights found, will start from scratch")
            return None

    def run(self, numHidden1, numHidden2=0, numEpochs=20, batchSize=512, codeSuffix='', useIncremental=True):
        x_train, y_train = self.loadData()
        
        if len(y_train) == 0:
            raise ValueError("No training data available! Cannot train model.")
        
        x_train = np.array(x_train, np.float32)
        numClasses = max(y_train) + 1

        train_data = tf.data.Dataset.from_tensor_slices((x_train, y_train))
        train_data = train_data.repeat().shuffle(5000).batch(batchSize).prefetch(1)

        layers = []
        if (numHidden1 > 0):
            layers += [ tf.keras.layers.Dense(numHidden1, activation='relu') ]
        if (numHidden2 > 0):
            layers += [ tf.keras.layers.Dense(numHidden2, activation='relu') ]
        
        layers += [ tf.keras.layers.Dense(numClasses) ];
        model = tf.keras.Sequential(layers)
        
        # Try to load existing weights for incremental learning
        if useIncremental:
            existing_weights = self.loadExistingWeights()
            if existing_weights:
                try:
                    input_dim = len(x_train[0])
                    
                    # Build model first to get layer shapes
                    model.build(input_shape=(None, input_dim))
                    
                    # Set weights if shapes match
                    layer_idx = 0
                    
                    # First hidden layer (Layer0)
                    if numHidden1 > 0:
                        if 'Layer0W' in existing_weights and 'Layer0B' in existing_weights:
                            expected_shape = (input_dim, numHidden1)
                            layer0_weights_flat = np.array(existing_weights['Layer0W'], dtype=np.float32)
                            layer0_bias = np.array(existing_weights['Layer0B'], dtype=np.float32)
                            
                            if len(layer0_weights_flat) == input_dim * numHidden1 and len(layer0_bias) == numHidden1:
                                layer0_weights = layer0_weights_flat.reshape(expected_shape)
                                model.layers[layer_idx].set_weights([layer0_weights, layer0_bias])
                                print("Loaded Layer0 weights (shape: %s)" % str(expected_shape))
                            else:
                                print("Warning: Layer0 shape mismatch. Expected %d weights, got %d" % 
                                      (input_dim * numHidden1, len(layer0_weights_flat)))
                        layer_idx += 1
                    
                    # Second hidden layer (if exists)
                    if numHidden2 > 0:
                        layer_idx += 1
                    
                    # Output layer (Layer1)
                    if 'Layer1W' in existing_weights and 'Layer1B' in existing_weights:
                        prev_layer_dim = numHidden2 if numHidden2 > 0 else numHidden1
                        expected_shape = (prev_layer_dim, numClasses)
                        layer1_weights_flat = np.array(existing_weights['Layer1W'], dtype=np.float32)
                        layer1_bias = np.array(existing_weights['Layer1B'], dtype=np.float32)
                        
                        if len(layer1_weights_flat) == prev_layer_dim * numClasses and len(layer1_bias) == numClasses:
                            layer1_weights = layer1_weights_flat.reshape(expected_shape)
                            model.layers[layer_idx].set_weights([layer1_weights, layer1_bias])
                            print("Loaded Layer1 weights (shape: %s)" % str(expected_shape))
                        else:
                            print("Warning: Layer1 shape mismatch. Expected %d weights, got %d" % 
                                  (prev_layer_dim * numClasses, len(layer1_weights_flat)))
                except Exception as e:
                    import traceback
                    print("Warning: Failed to set existing weights: %s" % str(e))
                    traceback.print_exc()
                    print("Will start training from scratch")
        
        model.compile(optimizer='adam',
                      loss=tf.keras.losses.SparseCategoricalCrossentropy(from_logits=True),
                      metrics=['accuracy'])

        model.fit(train_data,
          epochs=numEpochs,
          steps_per_epoch=100,
          verbose=0, callbacks=[TqdmCallback(verbose=2)])

        self.writeCodeFile(model, codeSuffix)
